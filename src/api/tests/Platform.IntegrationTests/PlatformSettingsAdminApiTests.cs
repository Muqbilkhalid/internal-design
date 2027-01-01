using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Application;
using Platform.Modules.Notifications.Senders;
using Platform.Modules.Notifications.Settings;
using Platform.SharedKernel;

namespace Platform.IntegrationTests;

/// <summary>
/// p11 M1 t2: <c>/api/v1/admin/settings/sms</c> (get, put, test send). Test users are named qa-p11m1-*; the settings row is reset after every test
/// and the audit rows of the test admins are removed in <see cref="DisposeAsync"/> (localhost *_dev / *_test only). Only the capturing SMS sender
/// or a fake is used: no real SMS is ever sent.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class PlatformSettingsAdminApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/v1/admin/settings/sms";
    private readonly List<Guid> _userIds = [];
    private readonly List<string> _mobiles = [];

    public async Task InitializeAsync() => await PlatformSettingsDb.ResetAsync(factory);

    public async Task DisposeAsync()
    {
        await PlatformSettingsDb.ResetAsync(factory);   // first: updated_by points at a test admin
        await using var connection = await PlatformSettingsDb.OpenMigratorAsync(factory);
        var target = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        if (target.Host is not ("localhost" or "127.0.0.1" or "::1")
            || !(target.Database!.EndsWith("_dev", StringComparison.Ordinal) || target.Database.EndsWith("_test", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Refusing test clean-up: it only runs on localhost *_dev / *_test databases.");
        }

        await using var tx = await connection.BeginTransactionAsync();
        const string sql = """
            alter table app.audit_log disable trigger trg_audit_log_append_only;
            delete from app.audit_log where actor_user_id = any(@ids);
            alter table app.audit_log enable trigger trg_audit_log_append_only;
            delete from app.otp_requests where destination = any(@mobiles);
            delete from app.role_grants where user_id = any(@ids);
            delete from app.users where id = any(@ids);
            """;
        await using var command = new NpgsqlCommand(sql, connection, tx);
        command.Parameters.AddWithValue("ids", _userIds.ToArray());
        command.Parameters.AddWithValue("mobiles", _mobiles.ToArray());
        await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    // ---------------------------------------------------------------- helpers

    private string NewMobile()
    {
        var number = "+9665" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
        _mobiles.Add(number);
        return number;
    }

    private async Task<(Guid Id, string Email)> CreateUserAsync(string role)
    {
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var email = $"qa-p11m1-{id:N}@test.local";
        await using var connection = await PlatformSettingsDb.OpenMigratorAsync(factory);
        await using var command = new NpgsqlCommand(
            "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, security_stamp, preferred_language) " +
            "values (@id, @id::text, @id::text, 'qa-p11m1 user', @e, @ne, true, 'x', 'EN'); " +
            "insert into app.role_grants (id, user_id, role) values (@gid, @id, @role)", connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("e", email);
        command.Parameters.AddWithValue("ne", email.ToUpperInvariant());
        command.Parameters.AddWithValue("gid", Guid.CreateVersion7());
        command.Parameters.AddWithValue("role", role);
        await command.ExecuteNonQueryAsync();
        return (id, email);
    }

    private static HttpClient ClientWith(HttpClient client, string? token)
    {
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    private static string Token(WebApplicationFactoryHost host, Guid id, string role, params string[] amr)
        => host.Services.GetRequiredService<JwtTokenService>().CreateAccessToken(id, [role], "EN", amr);

    /// <summary>Wraps the host (the default factory or a derived one) so helpers accept both.</summary>
    private sealed record WebApplicationFactoryHost(IServiceProvider Services, Func<HttpClient> Create);

    private WebApplicationFactoryHost Main => new(factory.Services, factory.CreateClient);

    private async Task<(HttpClient Client, Guid Id, string Email)> AdminAsync(WebApplicationFactoryHost? host = null)
    {
        host ??= Main;
        var (id, email) = await CreateUserAsync("ADMIN");
        return (ClientWith(host.Create(), Token(host, id, Roles.Admin, "pwd", "mfa")), id, email);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    /// <summary>The PUT body from a GET answer, with the fields to change.</summary>
    private static Dictionary<string, object?> BodyFrom(JsonElement get, params (string Key, object? Value)[] changes)
    {
        var body = new Dictionary<string, object?>
        {
            ["provider"] = get.GetProperty("provider").GetString(),
            ["senderName"] = get.GetProperty("senderName").GetString(),
            ["otpTemplateAr"] = get.GetProperty("otpTemplateAr").GetString(),
            ["otpTemplateEn"] = get.GetProperty("otpTemplateEn").GetString(),
            ["otpCodeLength"] = get.GetProperty("otpCodeLength").GetInt32(),
            ["wrongTriesPerCode"] = get.GetProperty("wrongTriesPerCode").GetInt32(),
            ["failedCodesBeforeLock"] = get.GetProperty("failedCodesBeforeLock").GetInt32(),
            ["lockMinutes"] = get.GetProperty("lockMinutes").GetInt32(),
            ["supportEmail"] = get.GetProperty("supportEmail").GetString(),
            ["version"] = get.GetProperty("version").GetUInt32(),
        };
        foreach (var (key, value) in changes)
        {
            body[key] = value;
        }

        return body;
    }

    private static async Task<JsonElement> GetAsync(HttpClient admin)
    {
        var response = await admin.GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await JsonOf(response);
    }

    private async Task<List<(string Action, string? Old, string? New)>> AuditAsync(Guid actor)
    {
        await using var c = await PlatformSettingsDb.OpenMigratorAsync(factory);
        await using var cmd = new NpgsqlCommand("select action, old_values::text, new_values::text from app.audit_log where actor_user_id = @a and entity_type = 'PLATFORM_SETTINGS' order by seq", c);
        cmd.Parameters.AddWithValue("a", actor);
        var rows = new List<(string, string?, string?)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add((reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return rows;
    }

    private sealed class FakeBalance(Func<CancellationToken, Task<decimal>> read) : ISmsBalanceProvider
    {
        public Task<decimal> GetBalanceAsync(CancellationToken cancellationToken) => read(cancellationToken);
    }

    private sealed class ThrowingSms(SmsFailureReason reason) : ISmsSender
    {
        public Task SendAsync(SmsMessage message, CancellationToken cancellationToken) => throw new SmsSendException(reason, "M-test", "fake failure");
    }

    // ---------------------------------------------------------------- access

    [Fact]
    public async Task Anonymous_is_401_a_client_and_an_admin_without_the_second_factor_are_403_on_all_three_endpoints()
    {
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync(Url, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(Url + "/test", new { phone = NewMobile() })).StatusCode);

        var (clientId, _) = await CreateUserAsync("CLIENT");
        var (adminId, _) = await CreateUserAsync("ADMIN");
        foreach (var token in new[] { Token(Main, clientId, Roles.Client, "pwd"), Token(Main, adminId, Roles.Admin, "pwd") })
        {
            using var client = ClientWith(factory.CreateClient(), token);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(Url, new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Url + "/test", new { phone = NewMobile() })).StatusCode);
        }

        Assert.DoesNotContain(factory.Texts, t => t.Template == SmsSettingsAdminService.TestTemplate && _mobiles.Contains(t.ToE164));
    }

    // ---------------------------------------------------------------- get

    [Fact]
    public async Task Get_returns_every_field_and_never_credentials()
    {
        var (admin, _, _) = await AdminAsync();
        var get = await GetAsync(admin);
        Assert.Equal("Dev", get.GetProperty("provider").GetString());
        Assert.Equal(6, get.GetProperty("otpCodeLength").GetInt32());
        Assert.Equal(3, get.GetProperty("wrongTriesPerCode").GetInt32());
        Assert.Equal(3, get.GetProperty("failedCodesBeforeLock").GetInt32());
        Assert.Equal(1440, get.GetProperty("lockMinutes").GetInt32());
        Assert.Equal("support@masar-tech.io", get.GetProperty("supportEmail").GetString());
        Assert.Contains("{code}", get.GetProperty("otpTemplateEn").GetString());
        Assert.False(get.GetProperty("credentialsSet").GetBoolean());
        Assert.Equal(JsonValueKind.Null, get.GetProperty("balance").ValueKind);
        Assert.Equal("not_configured", get.GetProperty("balanceError").GetString());
        Assert.False(get.GetProperty("productionMode").GetBoolean());
        Assert.True(get.TryGetProperty("version", out _) && get.TryGetProperty("updatedAt", out _));
        var text = get.GetRawText();
        Assert.DoesNotContain("apiKey", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Get_shows_the_balance_or_a_balance_error_without_hanging()
    {
        var (_, _, _) = await AdminAsync();
        foreach (var (read, expectBalance, expectError) in new (Func<CancellationToken, Task<decimal>>, decimal?, string?)[]
        {
            (_ => Task.FromResult(12.5m), 12.5m, null),
            (_ => throw new SmsSendException(SmsFailureReason.InvalidLogin, "M0002", "x"), null, "invalid_login"),
            (async ct => { await Task.Delay(Timeout.Infinite, ct); return 0m; }, null, "timeout"),
            (_ => throw new InvalidOperationException("boom"), null, "unavailable"),
        })
        {
            using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<ISmsBalanceProvider>(new FakeBalance(read))));
            var (admin, _, _) = await AdminAsync(new WebApplicationFactoryHost(host.Services, host.CreateClient));
            var get = await GetAsync(admin);
            if (expectBalance is { } b)
            {
                Assert.Equal(b, get.GetProperty("balance").GetDecimal());
                Assert.Equal(JsonValueKind.Null, get.GetProperty("balanceError").ValueKind);
            }
            else
            {
                Assert.Equal(JsonValueKind.Null, get.GetProperty("balance").ValueKind);
                Assert.Equal(expectError, get.GetProperty("balanceError").GetString());
            }
        }
    }

    // ---------------------------------------------------------------- put

    [Fact]
    public async Task A_valid_put_applies_at_once_audits_the_diff_and_emails_the_admin()
    {
        var (admin, adminId, adminEmail) = await AdminAsync();
        var before = await GetAsync(admin);
        var put = await admin.PutAsJsonAsync(Url, BodyFrom(before, ("otpCodeLength", 5), ("lockMinutes", 60), ("senderName", " MasarTest "), ("otpTemplateEn", "Your code {code}")));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var saved = await JsonOf(put);
        Assert.Equal(5, saved.GetProperty("otpCodeLength").GetInt32());
        Assert.Equal("MasarTest", saved.GetProperty("senderName").GetString());
        Assert.Equal(adminId, saved.GetProperty("updatedBy").GetGuid());
        Assert.NotEqual(before.GetProperty("version").GetUInt32(), saved.GetProperty("version").GetUInt32());

        // applies without a restart: the next OTP request carries the new code length and uses the new template
        using var anonymous = factory.CreateClient();
        var mobile = NewMobile();
        var otp = await anonymous.PostAsJsonAsync("/api/v1/auth/otp/request", new { mobile, language = "EN" });
        Assert.Equal(HttpStatusCode.Accepted, otp.StatusCode);
        Assert.Equal(5, (await JsonOf(otp)).GetProperty("codeLength").GetInt32());
        var sms = factory.LastSms(mobile, "otp-sign-in")!;
        Assert.Equal(5, sms.Data!["code"].Length);
        Assert.Equal($"Your code {sms.Data["code"]}", sms.Text);

        // audit: who + only the changed fields, from and to
        var audit = Assert.Single(await AuditAsync(adminId));
        Assert.Equal("SMS_SETTINGS_UPDATED", audit.Action);
        using var oldValues = JsonDocument.Parse(audit.Old!);
        using var newValues = JsonDocument.Parse(audit.New!);
        Assert.Equal(6, oldValues.RootElement.GetProperty("otpCodeLength").GetInt32());
        Assert.Equal(5, newValues.RootElement.GetProperty("otpCodeLength").GetInt32());
        Assert.Equal(60, newValues.RootElement.GetProperty("lockMinutes").GetInt32());
        Assert.False(newValues.RootElement.TryGetProperty("supportEmail", out _));   // unchanged fields are not listed

        // the admin gets a note naming the fields
        var mail = factory.LastEmail(adminEmail, "sms-settings-changed")!;
        Assert.Contains("otpCodeLength", mail.Data!["fields"]);
        Assert.Contains("lockMinutes", mail.Body);
    }

    [Fact]
    public async Task A_put_without_changes_writes_nothing()
    {
        var (admin, adminId, _) = await AdminAsync();
        var get = await GetAsync(admin);
        var put = await admin.PutAsJsonAsync(Url, BodyFrom(get));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(get.GetProperty("version").GetUInt32(), (await JsonOf(put)).GetProperty("version").GetUInt32());
        Assert.Empty(await AuditAsync(adminId));
    }

    [Theory]
    [InlineData("provider", "Twilio", "invalid_value")]
    [InlineData("provider", "", "required")]
    [InlineData("senderName", "a-sender-name-that-is-far-too-long-to-accept", "too_long")]
    [InlineData("otpTemplateEn", "no placeholder", "must_contain_code")]
    [InlineData("otpTemplateAr", "بدون رمز", "must_contain_code")]
    [InlineData("otpTemplateEn", "", "required")]
    [InlineData("otpCodeLength", 3, "out_of_range")]
    [InlineData("otpCodeLength", 9, "out_of_range")]
    [InlineData("wrongTriesPerCode", 0, "out_of_range")]
    [InlineData("wrongTriesPerCode", 11, "out_of_range")]
    [InlineData("failedCodesBeforeLock", 0, "out_of_range")]
    [InlineData("failedCodesBeforeLock", 11, "out_of_range")]
    [InlineData("lockMinutes", 0, "out_of_range")]
    [InlineData("lockMinutes", 43201, "out_of_range")]
    [InlineData("supportEmail", "not-an-email", "invalid_email")]
    [InlineData("supportEmail", "", "required")]
    public async Task A_bad_field_is_400_validation_failed_with_the_field_error(string field, object value, string rule)
    {
        var (admin, adminId, _) = await AdminAsync();
        var get = await GetAsync(admin);
        var change = value is string s ? (object)s : Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
        var put = await admin.PutAsJsonAsync(Url, BodyFrom(get, (field, change)));
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        var problem = await JsonOf(put);
        Assert.Equal("validation_failed", problem.GetProperty("code").GetString());
        Assert.Equal(rule, problem.GetProperty("errors").GetProperty(field)[0].GetString());
        Assert.Empty(await AuditAsync(adminId));
        Assert.Equal(get.GetProperty("version").GetUInt32(), (await GetAsync(admin)).GetProperty("version").GetUInt32());   // nothing saved
    }

    [Fact]
    public async Task A_missing_field_or_version_is_reported_per_field()
    {
        var (admin, _, _) = await AdminAsync();
        var put = await admin.PutAsJsonAsync(Url, new { provider = "Dev" });
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        var errors = (await JsonOf(put)).GetProperty("errors");
        foreach (var field in new[] { "version", "senderName", "otpTemplateAr", "otpTemplateEn", "otpCodeLength", "wrongTriesPerCode", "failedCodesBeforeLock", "lockMinutes", "supportEmail" })
        {
            Assert.Equal("required", errors.GetProperty(field)[0].GetString());
        }
    }

    [Fact]
    public async Task A_stale_version_is_409_concurrency_conflict()
    {
        var (admin, _, _) = await AdminAsync();
        var (other, _, _) = await AdminAsync();
        var first = await GetAsync(admin);
        var stale = BodyFrom(first, ("lockMinutes", 90));
        Assert.Equal(HttpStatusCode.OK, (await other.PutAsJsonAsync(Url, BodyFrom(await GetAsync(other), ("lockMinutes", 120)))).StatusCode);

        var put = await admin.PutAsJsonAsync(Url, stale);
        Assert.Equal(HttpStatusCode.Conflict, put.StatusCode);
        Assert.Equal("concurrency_conflict", (await JsonOf(put)).GetProperty("code").GetString());
        Assert.Equal(120, (await GetAsync(admin)).GetProperty("lockMinutes").GetInt32());   // the first save stands
    }

    // ---------------------------------------------------------------- production

    [Theory]
    [InlineData("otpCodeLength", 4, "not_allowed_in_production")]
    [InlineData("otpCodeLength", 5, "not_allowed_in_production")]
    [InlineData("senderName", "auth-mseg", "not_allowed_in_production")]
    [InlineData("senderName", "", "required")]
    [InlineData("otpTemplateEn", "Pin Code is: {code}", "not_allowed_in_production")]
    [InlineData("otpTemplateAr", "pin code is: {code}", "not_allowed_in_production")]
    [InlineData("provider", "Dev", "not_allowed_in_production")]
    public async Task In_Production_the_free_test_values_and_short_codes_are_refused(string field, object value, string rule)
    {
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(new RuntimeMode(true))));
        var (admin, adminId, _) = await AdminAsync(new WebApplicationFactoryHost(host.Services, host.CreateClient));
        var get = await GetAsync(admin);
        Assert.True(get.GetProperty("productionMode").GetBoolean());
        var change = value is string s ? (object)s : Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
        var put = await admin.PutAsJsonAsync(Url, BodyFrom(get, ("provider", "Msegat"), ("senderName", "Masar"), (field, change)));
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        var problem = await JsonOf(put);
        Assert.Equal("validation_failed", problem.GetProperty("code").GetString());
        Assert.Equal(rule, problem.GetProperty("errors").GetProperty(field)[0].GetString());
        Assert.Empty(await AuditAsync(adminId));
    }

    [Fact]
    public async Task In_Production_good_values_are_accepted()
    {
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(new RuntimeMode(true))));
        var (admin, _, _) = await AdminAsync(new WebApplicationFactoryHost(host.Services, host.CreateClient));
        var get = await GetAsync(admin);
        var put = await admin.PutAsJsonAsync(Url, BodyFrom(get, ("provider", "Msegat"), ("senderName", "Masar"), ("otpCodeLength", 6)));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal("Msegat", (await JsonOf(put)).GetProperty("provider").GetString());
    }

    // ---------------------------------------------------------------- CR-5 test-sender override

    [Fact]
    public async Task The_get_reports_the_override_off_by_default()
    {
        var (admin, _, _) = await AdminAsync();
        Assert.False((await GetAsync(admin)).GetProperty("testSenderOverride").GetBoolean());
    }

    [Fact]
    public async Task With_the_override_on_the_get_reports_it_and_Production_accepts_the_free_test_values()
    {
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(new RuntimeMode(true, true))));
        var (admin, _, _) = await AdminAsync(new WebApplicationFactoryHost(host.Services, host.CreateClient));
        var get = await GetAsync(admin);
        Assert.True(get.GetProperty("productionMode").GetBoolean());
        Assert.True(get.GetProperty("testSenderOverride").GetBoolean());
        var put = await admin.PutAsJsonAsync(Url, BodyFrom(get, ("provider", "Msegat"), ("senderName", "auth-mseg"), ("otpCodeLength", 4), ("otpTemplateEn", "Pin Code is: {code}"), ("otpTemplateAr", "Pin Code is: {code}")));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(4, (await JsonOf(put)).GetProperty("otpCodeLength").GetInt32());
    }

    [Fact]
    public async Task With_the_override_on_other_Production_rules_still_apply()
    {
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton(new RuntimeMode(true, true))));
        var (admin, _, _) = await AdminAsync(new WebApplicationFactoryHost(host.Services, host.CreateClient));
        var get = await GetAsync(admin);
        var put = await admin.PutAsJsonAsync(Url, BodyFrom(get, ("provider", "Dev"), ("senderName", "Masar"), ("otpCodeLength", 3)));
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        var errors = (await JsonOf(put)).GetProperty("errors");
        Assert.Equal("not_allowed_in_production", errors.GetProperty("provider")[0].GetString());
        Assert.Equal("out_of_range", errors.GetProperty("otpCodeLength")[0].GetString());
    }

    [Fact]
    public async Task The_start_up_audit_writes_one_system_entry_per_change_and_nothing_when_unchanged()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Platform.Persistence.AppDbContext>();
        await CleanOverrideAuditAsync();
        try
        {
            Assert.Null(await TestSenderOverrideAudit.RecordIfChangedAsync(db, false, TimeProvider.System, default));   // first start, off: nothing
            Assert.Equal(0, await CountOverrideAuditAsync());
            Assert.Equal(TestSenderOverrideAudit.ActionOn, await TestSenderOverrideAudit.RecordIfChangedAsync(db, true, TimeProvider.System, default));
            Assert.Null(await TestSenderOverrideAudit.RecordIfChangedAsync(db, true, TimeProvider.System, default));   // not repeated
            Assert.Equal(TestSenderOverrideAudit.ActionOff, await TestSenderOverrideAudit.RecordIfChangedAsync(db, false, TimeProvider.System, default));
            Assert.Null(await TestSenderOverrideAudit.RecordIfChangedAsync(db, false, TimeProvider.System, default));
            Assert.Equal(2, await CountOverrideAuditAsync());
        }
        finally
        {
            await CleanOverrideAuditAsync();
        }
    }

    private async Task<long> CountOverrideAuditAsync()
    {
        await using var c = await PlatformSettingsDb.OpenMigratorAsync(factory);
        await using var cmd = new NpgsqlCommand("select count(*) from app.audit_log where actor_type = 'SYSTEM' and actor_user_id is null and entity_type = 'PLATFORM_SETTINGS' and action like 'SMS_TEST_SENDER_OVERRIDE_%'", c);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task CleanOverrideAuditAsync()
    {
        await using var connection = await PlatformSettingsDb.OpenMigratorAsync(factory);
        var target = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        if (target.Host is not ("localhost" or "127.0.0.1" or "::1")
            || !(target.Database!.EndsWith("_dev", StringComparison.Ordinal) || target.Database.EndsWith("_test", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Refusing test clean-up: it only runs on localhost *_dev / *_test databases.");
        }

        await using var tx = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand("""
            alter table app.audit_log disable trigger trg_audit_log_append_only;
            delete from app.audit_log where entity_type = 'PLATFORM_SETTINGS' and action like 'SMS_TEST_SENDER_OVERRIDE_%';
            alter table app.audit_log enable trigger trg_audit_log_append_only;
            """, connection, tx);
        await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    // ---------------------------------------------------------------- test send

    [Fact]
    public async Task Test_send_uses_the_template_audits_a_masked_number_and_returns_it_masked()
    {
        var (admin, adminId, _) = await AdminAsync();
        var mobile = NewMobile();
        var response = await admin.PostAsJsonAsync(Url + "/test", new { phone = mobile, language = "EN" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await JsonOf(response);
        Assert.DoesNotContain(mobile[5..9], result.GetProperty("toMasked").GetString());   // middle digits hidden
        Assert.EndsWith(mobile[^4..], result.GetProperty("toMasked").GetString());

        var sent = factory.LastSms(mobile, SmsSettingsAdminService.TestTemplate)!;
        Assert.Equal(SmsTemplates.Render(SmsTemplates.DefaultOtpEn, "123456", 5), sent.Text);

        var audit = Assert.Single(await AuditAsync(adminId));
        Assert.Equal("SMS_TEST_SENT", audit.Action);
        Assert.DoesNotContain(mobile, audit.New!, StringComparison.Ordinal);
        Assert.Contains(mobile[^4..], audit.New!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Test_send_takes_a_local_number_and_refuses_a_bad_one()
    {
        var (admin, _, _) = await AdminAsync();
        var mobile = NewMobile();
        var local = "0" + mobile[4..];   // 05XXXXXXXX
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(Url + "/test", new { phone = local, language = "AR" })).StatusCode);
        Assert.Equal(SmsTemplates.Render(SmsTemplates.DefaultOtpAr, "123456", 5), factory.LastSms(mobile, SmsSettingsAdminService.TestTemplate)!.Text);

        var bad = await admin.PostAsJsonAsync(Url + "/test", new { phone = "12345" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("invalid_saudi_mobile", (await JsonOf(bad)).GetProperty("errors").GetProperty("phone")[0].GetString());
    }

    [Fact]
    public async Task Test_send_is_limited_to_five_per_admin_per_hour()
    {
        var (admin, _, _) = await AdminAsync();
        var (otherAdmin, _, _) = await AdminAsync();
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(Url + "/test", new { phone = NewMobile() })).StatusCode);
        }

        var sixth = await admin.PostAsJsonAsync(Url + "/test", new { phone = NewMobile() });
        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
        Assert.Equal("rate_limited", (await JsonOf(sixth)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await otherAdmin.PostAsJsonAsync(Url + "/test", new { phone = NewMobile() })).StatusCode);   // per admin
    }

    [Fact]
    public async Task A_provider_refusal_is_422_sms_test_failed_with_the_reason_and_is_audited()
    {
        using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<ISmsSender>(new ThrowingSms(SmsFailureReason.InsufficientBalance))));
        var (admin, adminId, _) = await AdminAsync(new WebApplicationFactoryHost(host.Services, host.CreateClient));
        var mobile = NewMobile();
        var response = await admin.PostAsJsonAsync(Url + "/test", new { phone = mobile });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await JsonOf(response);
        Assert.Equal("sms_test_failed", problem.GetProperty("code").GetString());
        Assert.Equal("insufficient_balance", problem.GetProperty("errors").GetProperty("reason")[0].GetString());
        var audit = Assert.Single(await AuditAsync(adminId));
        Assert.Equal("SMS_TEST_FAILED", audit.Action);
        Assert.DoesNotContain(mobile, audit.New!, StringComparison.Ordinal);
    }
}
