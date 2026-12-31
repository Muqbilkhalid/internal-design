using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Platform.Modules.Identity.Application;
using Platform.Modules.Identity.Domain;

namespace Platform.IntegrationTests;

/// <summary>
/// p11 M1 t4 (CR-3): account lock after 3 fully failed codes in a row, the one <c>account_locked</c> answer on every sign-in path, the lazy
/// 24 h lift (fake clock), admin unlock, the last-admin rule and parallel safety. Users are qa-p11m1t4-*; fake senders only, no real SMS or email.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class AccountLockApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Base = "/api/v1/auth/";
    private const string Password = "Passw0rd-Test";
    private readonly List<string> _emails = [];
    private readonly List<string> _mobiles = [];
    private readonly List<Guid> _userIds = [];
    private readonly List<Guid> _deactivatedAdmins = [];
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private WebApplicationFactory<Program>? _host;

    private WebApplicationFactory<Program> Host => _host ??= factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(_clock)));

    public async Task InitializeAsync() => await PlatformSettingsDb.ResetAsync(factory);

    public async Task DisposeAsync()
    {
        _host?.Dispose();
        await PlatformSettingsDb.ResetAsync(factory);
        await using var connection = await PlatformSettingsDb.OpenMigratorAsync(factory);
        var target = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        if (target.Host is not ("localhost" or "127.0.0.1" or "::1")
            || !(target.Database!.EndsWith("_dev", StringComparison.Ordinal) || target.Database.EndsWith("_test", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Refusing test clean-up: only on localhost *_dev / *_test databases.");
        }

        await using var tx = await connection.BeginTransactionAsync();
        const string sql = """
            create temp table qa_ids on commit drop as
                select id from app.users where email like 'qa-p11m1t4-%@test.local' or mobile_e164 = any(@mobiles) or id = any(@ids);
            update app.users set status = 'ACTIVE' where id = any(@admins);
            alter table app.audit_log disable trigger trg_audit_log_append_only;
            delete from app.audit_log where actor_user_id in (select id from qa_ids) or (entity_type = 'USER' and entity_id in (select id from qa_ids));
            alter table app.audit_log enable trigger trg_audit_log_append_only;
            alter table app.security_events disable trigger trg_security_events_append_only;
            delete from app.security_events where user_id in (select id from qa_ids);
            alter table app.security_events enable trigger trg_security_events_append_only;
            delete from app.otp_requests where user_id in (select id from qa_ids) or destination = any(@mobiles) or destination = any(@emails);
            delete from app.user_action_tokens where user_id in (select id from qa_ids);
            delete from app.refresh_tokens where user_id in (select id from qa_ids);
            alter table app.consents disable trigger trg_consents_append_only;
            delete from app.consents where user_id in (select id from qa_ids);
            alter table app.consents enable trigger trg_consents_append_only;
            delete from app.role_grants where user_id in (select id from qa_ids);
            delete from app.users where id in (select id from qa_ids);
            """;
        await using var command = new NpgsqlCommand(sql, connection, tx);
        command.Parameters.AddWithValue("mobiles", _mobiles.ToArray());
        command.Parameters.AddWithValue("emails", _emails.ToArray());
        command.Parameters.AddWithValue("ids", _userIds.ToArray());
        command.Parameters.AddWithValue("admins", _deactivatedAdmins.ToArray());
        await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    // ---------------------------------------------------------------- helpers

    private async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var c = await PlatformSettingsDb.OpenMigratorAsync(factory);
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in parameters)
        {
            cmd.Parameters.AddWithValue(n, v);
        }

        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var c = await PlatformSettingsDb.OpenMigratorAsync(factory);
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in parameters)
        {
            cmd.Parameters.AddWithValue(n, v);
        }

        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    private string NewEmail()
    {
        var email = $"qa-p11m1t4-{Guid.NewGuid():N}@test.local";
        _emails.Add(email);
        return email;
    }

    private string NewMobile()
    {
        var number = "+9665" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
        _mobiles.Add(number);
        return number;
    }

    private async Task<Guid> CreateUserAsync(string role, string email, bool emailConfirmed = true, bool withPassword = true)
    {
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var hash = withPassword ? new PasswordHasher<AppUser>().HashPassword(new AppUser(), Password) : null;
        await ExecAsync(
            "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, password_hash, security_stamp, preferred_language) " +
            "values (@id, @id::text, @id::text, 'qa-p11m1t4 user', @e, @ne, @ec, @h, 'x', 'EN'); " +
            "insert into app.role_grants (id, user_id, role) values (@gid, @id, @role)",
            ("id", id), ("e", email), ("ne", email.ToUpperInvariant()), ("ec", emailConfirmed), ("h", (object?)hash ?? DBNull.Value), ("gid", Guid.CreateVersion7()), ("role", role));
        return id;
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    private string Token(Guid id, string role, params string[] amr)
        => Host.Services.GetRequiredService<JwtTokenService>().CreateAccessToken(id, [role], "EN", amr);

    private HttpClient AdminClient(Guid id)
    {
        var client = Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(id, Platform.SharedKernel.Roles.Admin, "pwd", "mfa"));
        return client;
    }

    private async Task AgeAsync(string destinationOrUserId, bool byUser)
    {
        // Moves the resend gap away (codes can only be re-requested every 60 s).
        if (byUser)
        {
            await ExecAsync("update app.otp_requests set created_at = created_at - interval '90 seconds' where user_id = @u::uuid", ("u", destinationOrUserId));
            await ExecAsync("update app.user_action_tokens set created_at = created_at - interval '90 seconds' where user_id = @u::uuid", ("u", destinationOrUserId));
        }
        else
        {
            await ExecAsync("update app.otp_requests set created_at = created_at - interval '90 seconds' where destination = @d", ("d", destinationOrUserId));
        }
    }

    // ---- SMS sign-in helpers (the fake sender captures the code)

    private async Task<HttpResponseMessage> RequestOtpAsync(HttpClient client, string mobile)
    {
        await AgeAsync(mobile, byUser: false);
        return await client.PostAsJsonAsync(Base + "otp/request", new { mobile });
    }

    private static Task<HttpResponseMessage> VerifyOtpAsync(HttpClient client, string mobile, string code)
        => client.PostAsJsonAsync(Base + "otp/verify", new { mobile, code, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" });

    private string CodeFor(string mobile) => factory.LastSms(mobile, "otp-sign-in")!.Data!["code"];

    private static string Wrong(string right) => right == "000000" ? "111111" : "000000";

    /// <summary>Asks for a fresh code and uses it up with 3 wrong tries. Returns the answer of the last (locking) try.</summary>
    private async Task<HttpResponseMessage> FailCodeAsync(HttpClient client, string mobile)
    {
        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
        var wrong = Wrong(CodeFor(mobile));
        HttpResponseMessage last = null!;
        for (var i = 0; i < 3; i++)
        {
            last = await VerifyOtpAsync(client, mobile, wrong);
        }

        return last;
    }

    private async Task<HttpResponseMessage> SignInAsync(HttpClient client, string mobile)
    {
        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
        return await VerifyOtpAsync(client, mobile, CodeFor(mobile));
    }

    private async Task<(Guid Id, string Mobile, string Refresh)> SignedUpClientAsync(HttpClient client)
    {
        var mobile = NewMobile();
        var ok = await SignInAsync(client, mobile);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var id = await ScalarAsync<Guid>("select id from app.users where mobile_e164 = @m", ("m", mobile));
        _userIds.Add(id);
        return (id, mobile, (await JsonOf(ok)).GetProperty("refreshToken").GetString()!);
    }

    private Task<int> CounterAsync(Guid id) => ScalarAsync<int>("select consecutive_failed_codes::int from app.users where id = @id", ("id", id));

    private Task<bool> IsLockedAsync(Guid id) => ScalarAsync<bool>("select locked_until is not null from app.users where id = @id", ("id", id));

    private Task LockNowAsync(Guid id)
        => ExecAsync("update app.users set locked_until = @u, locked_at = @a, lock_reason = 'too_many_wrong_codes' where id = @id",
            ("u", _clock.GetUtcNow().AddHours(24)), ("a", _clock.GetUtcNow()), ("id", id));

    private static async Task AssertLockedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await JsonOf(response);
        Assert.Equal("account_locked", body.GetProperty("code").GetString());
        Assert.Equal("support@masar-tech.io", body.GetProperty("supportEmail").GetString());
        Assert.True(body.TryGetProperty("lockedUntil", out var until) && until.ValueKind == JsonValueKind.String);
    }

    private Task<int> AuditCountAsync(Guid id, string action)
        => ScalarAsync<int>("select count(*)::int from app.audit_log where entity_type = 'USER' and entity_id = @id and action = @a", ("id", id), ("a", action));

    // ---------------------------------------------------------------- counting and locking

    [Fact]
    public async Task Three_fully_failed_codes_lock_the_account_and_end_its_sessions()
    {
        var client = Host.CreateClient();
        var (id, mobile, refresh) = await SignedUpClientAsync(client);
        var start = _clock.GetUtcNow();

        await FailCodeAsync(client, mobile);
        await FailCodeAsync(client, mobile);
        Assert.Equal(2, await CounterAsync(id));
        Assert.False(await IsLockedAsync(id));
        await FailCodeAsync(client, mobile);

        Assert.True(await IsLockedAsync(id));
        Assert.Equal("too_many_wrong_codes", await ScalarAsync<string>("select lock_reason from app.users where id = @id", ("id", id)));
        var until = await ScalarAsync<DateTime>("select locked_until from app.users where id = @id", ("id", id));
        Assert.InRange(new DateTimeOffset(DateTime.SpecifyKind(until, DateTimeKind.Utc)), start.AddHours(24).AddSeconds(-5), start.AddHours(24).AddSeconds(5));
        Assert.Equal(1, await AuditCountAsync(id, "USER_LOCKED"));
        Assert.Equal(0, await ScalarAsync<int>("select count(*)::int from app.refresh_tokens where user_id = @id and revoked_at is null", ("id", id)));
        Assert.Equal("LOCKED", await ScalarAsync<string>("select revoked_reason from app.refresh_tokens where user_id = @id order by created_at desc limit 1", ("id", id)));

        // the next sign-in attempt and the old refresh token both get the one locked answer
        await AssertLockedAsync(await VerifyOtpAsync(client, mobile, "123456"));
        await AssertLockedAsync(await client.PostAsJsonAsync(Base + "refresh", new { refreshToken = refresh }));
    }

    [Fact]
    public async Task A_success_in_between_resets_the_counter()
    {
        var client = Host.CreateClient();
        var (id, mobile, _) = await SignedUpClientAsync(client);

        await FailCodeAsync(client, mobile);
        await FailCodeAsync(client, mobile);
        Assert.Equal(2, await CounterAsync(id));
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, mobile)).StatusCode);
        Assert.Equal(0, await CounterAsync(id));

        await FailCodeAsync(client, mobile);
        await FailCodeAsync(client, mobile);
        Assert.Equal(2, await CounterAsync(id));
        Assert.False(await IsLockedAsync(id));
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, mobile)).StatusCode);
    }

    [Fact]
    public async Task Two_wrong_tries_on_a_code_never_count_and_a_replaced_code_does_not_count()
    {
        var client = Host.CreateClient();
        var (id, mobile, _) = await SignedUpClientAsync(client);

        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
        var wrong = Wrong(CodeFor(mobile));
        await VerifyOtpAsync(client, mobile, wrong);
        await VerifyOtpAsync(client, mobile, wrong);
        // a new code replaces the half-used one: nothing counted
        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
        Assert.Equal(0, await CounterAsync(id));
    }

    [Fact]
    public async Task Failed_codes_of_a_number_with_no_account_lock_nothing()
    {
        var client = Host.CreateClient();
        var mobile = NewMobile();
        for (var i = 0; i < 4; i++)
        {
            await FailCodeAsync(client, mobile);
        }

        Assert.Equal(0, await ScalarAsync<int>("select count(*)::int from app.users where mobile_e164 = @m", ("m", mobile)));
        Assert.Equal(0, await ScalarAsync<int>("select count(*)::int from app.audit_log where action = 'USER_LOCKED' and occurred_at > now() - interval '1 minute' and new_values::text like '%' || @m || '%'", ("m", mobile)));
        // the number can still ask for a code
        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
    }

    // ---------------------------------------------------------------- every sign-in path answers account_locked

    [Fact]
    public async Task Every_sign_in_path_answers_account_locked_with_the_support_email()
    {
        var client = Host.CreateClient();

        // email + password (and a Google token with the same verified email)
        var email = NewEmail();
        var id = await CreateUserAsync("CLIENT", email);
        var login = await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var refresh = (await JsonOf(login)).GetProperty("refreshToken").GetString()!;
        await LockNowAsync(id);
        await AssertLockedAsync(await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" }));
        // a wrong password must not reveal the lock
        var wrongPassword = await client.PostAsJsonAsync(Base + "login/email", new { email, password = "Wrong-Passw0rd", clientType = "mobile" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        await AssertLockedAsync(await client.PostAsJsonAsync(Base + "refresh", new { refreshToken = refresh }));
        var google = factory.Idp.Mint("g-" + Guid.NewGuid().ToString("N"), ApiFactory.GoogleWebClientId, email: email, emailVerified: true);
        await AssertLockedAsync(await client.PostAsJsonAsync(Base + "external/google", new { idToken = google, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" }));

        // SMS: the request is silent (same answer, no text), the verify answers locked
        var (_, mobile, _) = await SignedUpClientAsync(client);
        var mobileId = _userIds[^1];
        await LockNowAsync(mobileId);
        var before = factory.Texts.Count;
        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
        Assert.Equal(before, factory.Texts.Count);
        await AssertLockedAsync(await VerifyOtpAsync(client, mobile, "123456"));

        // email code (verification of a new account)
        var unverified = NewEmail();
        var unverifiedId = await CreateUserAsync("CLIENT", unverified, emailConfirmed: false, withPassword: false);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Base + "verify-email/resend", new { email = unverified })).StatusCode);
        var emailCode = factory.LastEmail(unverified, "email-verification")!.Data!["code"];
        await LockNowAsync(unverifiedId);
        await AssertLockedAsync(await client.PostAsJsonAsync(Base + "verify-email", new { email = unverified, code = emailCode }));

        // admin second factor: verify and send answer locked after the first factor was proven
        var adminEmail = NewEmail();
        var adminId = await CreateUserAsync("ADMIN", adminEmail);
        var challenge = await JsonOf(await client.PostAsJsonAsync(Base + "login/email", new { email = adminEmail, password = Password, clientType = "mobile" }));
        var mfaToken = challenge.GetProperty("mfaToken").GetString()!;
        var mfaCode = factory.LastEmail(adminEmail, "admin-mfa")!.Data!["code"];
        await LockNowAsync(adminId);
        await AssertLockedAsync(await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code = mfaCode }));
        await AssertLockedAsync(await client.PostAsJsonAsync(Base + "mfa/send", new { mfaToken, channel = "email" }));
        await AssertLockedAsync(await client.PostAsJsonAsync(Base + "login/email", new { email = adminEmail, password = Password, clientType = "mobile" }));
    }

    [Fact]
    public async Task The_lock_lifts_itself_after_24_hours_on_the_fake_clock()
    {
        var client = Host.CreateClient();
        var (id, mobile, _) = await SignedUpClientAsync(client);
        for (var i = 0; i < 3; i++)
        {
            await FailCodeAsync(client, mobile);
        }

        Assert.True(await IsLockedAsync(id));
        _clock.Advance(TimeSpan.FromHours(23) + TimeSpan.FromMinutes(59));
        await AssertLockedAsync(await VerifyOtpAsync(client, mobile, "123456"));

        _clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(2));
        var signIn = await SignInAsync(client, mobile);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        Assert.False(await IsLockedAsync(id));
        Assert.Equal(0, await CounterAsync(id));
        Assert.Equal("too_many_wrong_codes", await ScalarAsync<string?>("select coalesce(lock_reason, 'too_many_wrong_codes') from app.users where id = @id", ("id", id)));
    }

    // ---------------------------------------------------------------- admin unlock and lists

    [Fact]
    public async Task An_admin_unlocks_a_client_and_the_lists_show_the_lock()
    {
        var client = Host.CreateClient();
        var (id, mobile, _) = await SignedUpClientAsync(client);
        for (var i = 0; i < 3; i++)
        {
            await FailCodeAsync(client, mobile);
        }

        var adminId = await CreateUserAsync("ADMIN", NewEmail());
        using var admin = AdminClient(adminId);

        var detailResponse = await admin.GetAsync($"/api/v1/admin/clients/{id}");
        Assert.True(detailResponse.StatusCode == HttpStatusCode.OK, await detailResponse.Content.ReadAsStringAsync());
        var detail = await JsonOf(detailResponse);
        Assert.True(detail.GetProperty("isLocked").GetBoolean());
        Assert.Equal("too_many_wrong_codes", detail.GetProperty("lockReason").GetString());
        Assert.Equal(JsonValueKind.String, detail.GetProperty("lockedUntil").ValueKind);
        Assert.Equal(JsonValueKind.String, detail.GetProperty("lockedAt").ValueKind);

        var lockedList = await JsonOf(await admin.GetAsync("/api/v1/admin/clients?locked=true&pageSize=100"));
        Assert.Contains(lockedList.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetGuid() == id && i.GetProperty("isLocked").GetBoolean());
        var openList = await JsonOf(await admin.GetAsync("/api/v1/admin/clients?locked=false&pageSize=100"));
        Assert.DoesNotContain(openList.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetGuid() == id);

        var unlocked = await admin.PostAsync($"/api/v1/admin/users/{id}/unlock", null);
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
        Assert.False((await JsonOf(unlocked)).GetProperty("isLocked").GetBoolean());
        Assert.False(await IsLockedAsync(id));
        Assert.Equal(0, await CounterAsync(id));
        Assert.Equal(1, await AuditCountAsync(id, "USER_UNLOCKED"));
        Assert.Equal(adminId, await ScalarAsync<Guid>("select actor_user_id from app.audit_log where action = 'USER_UNLOCKED' and entity_id = @id", ("id", id)));

        // idempotent: nothing to lift, still 200, no second audit row
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/admin/users/{id}/unlock", null)).StatusCode);
        Assert.Equal(1, await AuditCountAsync(id, "USER_UNLOCKED"));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/v1/admin/users/{Guid.NewGuid()}/unlock", null)).StatusCode);

        // and the person can sign in again at once
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, mobile)).StatusCode);
    }

    [Fact]
    public async Task Only_an_admin_with_a_second_factor_can_unlock()
    {
        var clientUser = await CreateUserAsync("CLIENT", NewEmail());
        var target = await CreateUserAsync("CLIENT", NewEmail());
        await LockNowAsync(target);

        var anonymous = Host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync($"/api/v1/admin/users/{target}/unlock", null)).StatusCode);

        using var asClient = Host.CreateClient();
        asClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(clientUser, Platform.SharedKernel.Roles.Client, "pwd"));
        Assert.Equal(HttpStatusCode.Forbidden, (await asClient.PostAsync($"/api/v1/admin/users/{target}/unlock", null)).StatusCode);

        var adminId = await CreateUserAsync("ADMIN", NewEmail());
        using var noMfa = Host.CreateClient();
        noMfa.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(adminId, Platform.SharedKernel.Roles.Admin, "pwd"));
        Assert.Equal(HttpStatusCode.Forbidden, (await noMfa.PostAsync($"/api/v1/admin/users/{target}/unlock", null)).StatusCode);
        Assert.True(await IsLockedAsync(target));
    }

    // ---------------------------------------------------------------- admins: temporary lock, never the last one

    /// <summary>Fails three admin second-factor codes (3 wrong tries each) after the first factor.</summary>
    private async Task FailAdminCodesAsync(HttpClient client, string email, Guid id, int codes)
    {
        var challenge = await JsonOf(await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" }));
        var mfaToken = challenge.GetProperty("mfaToken").GetString()!;
        for (var c = 0; c < codes; c++)
        {
            if (c > 0)
            {
                await AgeAsync(id.ToString(), byUser: true);
                var sent = await client.PostAsJsonAsync(Base + "mfa/send", new { mfaToken, channel = "email" });
                Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
                mfaToken = (await JsonOf(sent)).GetProperty("mfaToken").GetString()!;
            }

            var wrong = Wrong(factory.LastEmail(email, "admin-mfa")!.Data!["code"]);
            for (var t = 0; t < 3; t++)
            {
                await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code = wrong });
            }
        }
    }

    /// <summary>Makes the two test admins the only active admins (others are put back in the clean-up).</summary>
    private async Task OnlyTheseAdminsAsync(params Guid[] keep)
    {
        await using var c = await PlatformSettingsDb.OpenMigratorAsync(factory);
        await using var cmd = new NpgsqlCommand(
            "update app.users set status = 'DEACTIVATED' where status = 'ACTIVE' and id <> all(@keep) " +
            "and id in (select user_id from app.role_grants where role = 'ADMIN' and revoked_at is null) returning id", c);
        cmd.Parameters.AddWithValue("keep", keep);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            _deactivatedAdmins.Add(reader.GetGuid(0));
        }
    }

    [Fact]
    public async Task The_last_active_admin_is_never_locked_and_an_admin_is_locked_while_another_is_free()
    {
        var client = Host.CreateClient();
        var emailA = NewEmail();
        var emailB = NewEmail();
        var a = await CreateUserAsync("ADMIN", emailA);
        var b = await CreateUserAsync("ADMIN", emailB);
        await OnlyTheseAdminsAsync(a, b);
        try
        {
            // two free admins: A is locked (temporary lock, like anyone else)
            await FailAdminCodesAsync(client, emailA, a, 3);
            Assert.True(await IsLockedAsync(a));
            Assert.Equal(1, await AuditCountAsync(a, "USER_LOCKED"));

            // B is now the last active, unlocked admin: three failed codes lock nothing
            await FailAdminCodesAsync(client, emailB, b, 3);
            Assert.False(await IsLockedAsync(b));
            Assert.Equal(0, await CounterAsync(b));
            Assert.Equal(1, await AuditCountAsync(b, "USER_LOCK_SKIPPED"));
            Assert.Equal(0, await AuditCountAsync(b, "USER_LOCKED"));
            var reason = await ScalarAsync<string>("select reason from app.audit_log where action = 'USER_LOCK_SKIPPED' and entity_id = @id", ("id", b));
            Assert.Equal("lock_skipped_last_admin", reason);
        }
        finally
        {
            await ExecAsync("update app.users set status = 'ACTIVE' where id = any(@ids)", ("ids", _deactivatedAdmins.ToArray()));
        }
    }

    // ---------------------------------------------------------------- parallel safety

    [Fact]
    public async Task Parallel_wrong_tries_on_one_code_count_that_code_exactly_once()
    {
        var client = Host.CreateClient();
        var (id, mobile, _) = await SignedUpClientAsync(client);
        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
        var wrong = Wrong(CodeFor(mobile));

        var answers = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => VerifyOtpAsync(client, mobile, wrong)));
        Assert.All(answers, a => Assert.NotEqual(HttpStatusCode.OK, a.StatusCode));
        Assert.Equal(1, await CounterAsync(id));
    }

    [Fact]
    public async Task Parallel_locking_tries_lock_exactly_once()
    {
        var client = Host.CreateClient();
        var (id, mobile, _) = await SignedUpClientAsync(client);
        // two codes already failed completely, the third has one try left
        await ExecAsync("update app.users set consecutive_failed_codes = 2 where id = @id", ("id", id));
        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
        await ExecAsync("update app.otp_requests set attempts = max_attempts - 1 where destination = @m and consumed_at is null", ("m", mobile));
        var wrong = Wrong(CodeFor(mobile));

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => VerifyOtpAsync(client, mobile, wrong)));
        Assert.True(await IsLockedAsync(id));
        Assert.Equal(3, await CounterAsync(id));
        Assert.Equal(1, await AuditCountAsync(id, "USER_LOCKED"));
    }
}
