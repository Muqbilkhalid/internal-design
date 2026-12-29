using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Domain;

namespace Platform.IntegrationTests;

/// <summary>
/// Account self-service on dsr_dev (B1 M1 t3): language, re-authentication by OTP, account deletion (FR-10) and the PDPL export.
/// Every row a test creates is removed in <see cref="DisposeAsync"/> (localhost *_dev / *_test only).
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class AccountSelfServiceApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Password = "Passw0rd-Test";
    private const string Base = "/api/v1/auth/";
    private readonly List<Guid> _userIds = [];
    private readonly List<Guid> _projectIds = [];
    private readonly List<string> _mobiles = [];
    private readonly DateTimeOffset _started = DateTimeOffset.UtcNow.AddSeconds(-5);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var connection = await OpenAsync();
        var target = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        if (target.Host is not ("localhost" or "127.0.0.1" or "::1")
            || !(target.Database!.EndsWith("_dev", StringComparison.Ordinal) || target.Database.EndsWith("_test", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Refusing test clean-up: it only runs on localhost *_dev / *_test databases.");
        }

        await using var tx = await connection.BeginTransactionAsync();
        const string sql = """
            set constraints all deferred;
            alter table app.security_events disable trigger trg_security_events_append_only;
            delete from app.security_events where user_id = any(@ids) or (user_id is null and occurred_at >= @since);
            alter table app.security_events enable trigger trg_security_events_append_only;
            update app.project_services set status = 'DRAFT', completed_at = null, current_assignment_id = null, current_freelancer_id = null where project_id = any(@projects);
            delete from app.service_assignments where project_id = any(@projects);
            delete from app.project_services where project_id = any(@projects);
            delete from app.projects where id = any(@projects);
            delete from app.otp_requests where user_id = any(@ids) or destination = any(@mobiles);
            delete from app.external_logins where user_id = any(@ids);
            delete from app.user_action_tokens where user_id = any(@ids);
            delete from app.refresh_tokens where user_id = any(@ids);
            alter table app.consents disable trigger trg_consents_append_only;
            delete from app.consents where user_id = any(@ids);
            alter table app.consents enable trigger trg_consents_append_only;
            delete from app.role_grants where user_id = any(@ids);
            delete from app.users where id = any(@ids);
            """;
        await using var command = new NpgsqlCommand(sql, connection, tx);
        command.Parameters.AddWithValue("ids", _userIds.ToArray());
        command.Parameters.AddWithValue("projects", _projectIds.ToArray());
        command.Parameters.AddWithValue("mobiles", _mobiles.ToArray());
        command.Parameters.AddWithValue("since", _started);
        await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("Migrator"));
        await connection.OpenAsync();
        return connection;
    }

    private static string NewEmail() => $"it-{Guid.NewGuid():N}@test.local";

    private string NewMobile()
    {
        var number = "+9665" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
        _mobiles.Add(number);
        return number;
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string> ErrorCode(HttpResponseMessage response) => (await JsonOf(response)).GetProperty("code").GetString()!;

    private static HttpRequestMessage WithBearer(HttpMethod method, string path, string token, object? body = null, string? reauth = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (reauth is not null)
        {
            request.Headers.Add("X-Reauth-Token", reauth);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return request;
    }

    private async Task<(Guid Id, string Email, string Access, string Refresh)> NewClientAsync(HttpClient client, string? mobile = null)
    {
        var email = NewEmail();
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var hash = new PasswordHasher<AppUser>().HashPassword(new AppUser(), Password);
        await using (var connection = await OpenAsync())
        {
            await using var command = new NpgsqlCommand(
                "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, mobile_e164, mobile_confirmed, password_hash, security_stamp, preferred_language) " +
                "values (@id, @id::text, @id::text, 'Test User', @e, @ne, true, @m, @mc, @h, 'x', 'EN'); " +
                "insert into app.role_grants (id, user_id, role) values (@gid, @id, 'CLIENT'); " +
                "insert into app.consents (id, user_id, document_type, document_version, language, channel) values (@cid, @id, 'TERMS', '2026-12', 'EN', 'WEB')", connection);
            command.Parameters.AddWithValue("id", id);
            command.Parameters.AddWithValue("e", email);
            command.Parameters.AddWithValue("ne", email.ToUpperInvariant());
            command.Parameters.AddWithValue("m", (object?)mobile ?? DBNull.Value);
            command.Parameters.AddWithValue("mc", mobile is not null);
            command.Parameters.AddWithValue("h", hash);
            command.Parameters.AddWithValue("gid", Guid.CreateVersion7());
            command.Parameters.AddWithValue("cid", Guid.CreateVersion7());
            await command.ExecuteNonQueryAsync();
        }

        var login = await JsonOf(await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" }));
        return (id, email, login.GetProperty("accessToken").GetString()!, login.GetProperty("refreshToken").GetString()!);
    }

    private async Task<string> ReauthAsync(HttpClient client, string access, object body)
    {
        var response = await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, body));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await JsonOf(response)).GetProperty("reauthToken").GetString()!;
    }

    private async Task<Guid> SeedServiceAsync(Guid clientId, string status)
    {
        var projectId = Guid.CreateVersion7();
        var serviceId = Guid.CreateVersion7();
        _projectIds.Add(projectId);
        var assigned = status is not ("DRAFT" or "WAITING_FOR_DESIGN" or "SUBMITTED");
        var freelancerId = Guid.CreateVersion7();
        var assignmentId = Guid.CreateVersion7();
        if (assigned)
        {
            _userIds.Add(freelancerId);
        }

        await using var connection = await OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        var sql = "insert into app.projects (id, reference, client_id, title, status) values (@p, @ref, @c, 'Test project', 'DRAFT'); ";
        if (assigned)
        {
            sql += "insert into app.users (id, user_name, normalized_user_name, full_name, security_stamp) values (@f, @f::text, @f::text, 'Test Freelancer', 'x'); ";
        }

        sql += "insert into app.project_services (id, project_id, service_no, reference, catalog_service_id, service_type, status, current_freelancer_id, current_assignment_id) " +
               "values (@s, @p, 1, @sref, (select id from app.catalog_services order by code limit 1), 'DESIGN', @st, " + (assigned ? "@f, @a" : "null, null") + "); ";
        if (assigned)
        {
            sql += "insert into app.service_assignments (id, project_service_id, project_id, freelancer_id, assignment_type, state) values (@a, @s, @p, @f, 'ADMIN_ASSIGNMENT', 'ACTIVE'); ";
        }

        await using var command = new NpgsqlCommand(sql, connection, tx);
        command.Parameters.AddWithValue("f", freelancerId);
        command.Parameters.AddWithValue("a", assignmentId);
        command.Parameters.AddWithValue("p", projectId);
        command.Parameters.AddWithValue("s", serviceId);
        command.Parameters.AddWithValue("ref", "T-" + projectId.ToString("N")[..12]);
        command.Parameters.AddWithValue("sref", "T-" + projectId.ToString("N")[..12] + "-1");
        command.Parameters.AddWithValue("c", clientId);
        command.Parameters.AddWithValue("st", status);
        await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        return serviceId;
    }

    private async Task SetServiceStatusAsync(Guid serviceId, string status)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand("update app.project_services set status = @st, completed_at = now() where id = @id", connection);
        command.Parameters.AddWithValue("st", status);
        command.Parameters.AddWithValue("id", serviceId);
        await command.ExecuteNonQueryAsync();
    }

    private async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (T)(await command.ExecuteScalarAsync())!;
    }

    // ---------------------------------------------------------------- FR-11

    [Fact]
    public async Task Language_can_be_changed_and_emails_follow_it()
    {
        using var client = factory.CreateClient();
        var user = await NewClientAsync(client);

        var invalid = await client.SendAsync(WithBearer(HttpMethod.Patch, "/api/v1/me", user.Access, new { preferredLanguage = "fr" }));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("validation_failed", await ErrorCode(invalid));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(WithBearer(HttpMethod.Patch, "/api/v1/me", user.Access, new { }))).StatusCode);

        var ok = await client.SendAsync(WithBearer(HttpMethod.Patch, "/api/v1/me", user.Access, new { preferredLanguage = "AR" }));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("AR", (await JsonOf(ok)).GetProperty("preferredLanguage").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(WithBearer(HttpMethod.Patch, "/api/v1/me", user.Access, new { preferredLanguage = "ar" }))).StatusCode);

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Base + "password/forgot", new { email = user.Email })).StatusCode);
        Assert.Equal("AR", factory.LastEmail(user.Email, "password-reset")!.Language);

        await client.SendAsync(WithBearer(HttpMethod.Patch, "/api/v1/me", user.Access, new { preferredLanguage = "EN" }));
        Assert.Equal("EN", (await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", user.Access)))).GetProperty("preferredLanguage").GetString());
    }

    // ---------------------------------------------------------------- FR-10

    [Fact]
    public async Task Delete_needs_reauth_then_anonymizes_and_ends_every_session()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        var user = await NewClientAsync(client, mobile);
        // residual personal data that must be cleared (P3M1-3)
        await ExecAsync("update app.refresh_tokens set created_ip = '203.0.113.7' where user_id = @id; alter table app.consents disable trigger trg_consents_ip_clear_only; update app.consents set ip = '203.0.113.7' where user_id = @id; alter table app.consents enable trigger trg_consents_ip_clear_only", ("id", user.Id));
        Assert.Equal(1, await ScalarAsync<long>("select count(*) from app.consents where user_id = @id and ip is not null", ("id", user.Id)));
        // the token works before the deletion (and its status is cached)
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", user.Access))).StatusCode);

        var denied = await client.SendAsync(WithBearer(HttpMethod.Delete, "/api/v1/me", user.Access));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("reauth_required", await ErrorCode(denied));

        var reauth = await ReauthAsync(client, user.Access, new { password = Password });
        var deleted = await client.SendAsync(WithBearer(HttpMethod.Delete, "/api/v1/me", user.Access, reauth: reauth));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        Assert.Equal("DELETED", await ScalarAsync<string>("select status from app.users where id = @id", ("id", user.Id)));
        Assert.Equal("Deleted user", await ScalarAsync<string>("select full_name from app.users where id = @id", ("id", user.Id)));
        Assert.Equal(0, await ScalarAsync<long>("select count(*) from app.users where id = @id and (email is not null or mobile_e164 is not null or password_hash is not null or anonymized_at is null)", ("id", user.Id)));
        Assert.Equal(0, await ScalarAsync<long>("select count(*) from app.refresh_tokens where user_id = @id and revoked_at is null", ("id", user.Id)));
        Assert.Equal(1, await ScalarAsync<long>("select count(*) from app.security_events where user_id = @id and event_type = 'ACCOUNT_DELETED' and outcome = 'SUCCESS'", ("id", user.Id)));
        Assert.Equal(1, await ScalarAsync<long>("select count(*) from app.consents where user_id = @id", ("id", user.Id)));   // kept as proof of consent

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Base + "refresh", new { refreshToken = user.Refresh })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Base + "login/email", new { email = user.Email, password = Password })).StatusCode);
        // the access token issued before the deletion is rejected at once (not only after it expires)
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", user.Access))).StatusCode);
        Assert.Equal(0, await ScalarAsync<long>("select count(*) from app.refresh_tokens where user_id = @id and created_ip is not null", ("id", user.Id)));
        Assert.Equal(0, await ScalarAsync<long>("select count(*) from app.consents where user_id = @id and ip is not null", ("id", user.Id)));
    }

    [Fact]
    public async Task Delete_is_refused_with_409_while_a_service_is_active()
    {
        using var client = factory.CreateClient();
        var user = await NewClientAsync(client);
        var serviceId = await SeedServiceAsync(user.Id, "IN_PROGRESS");
        var reauth = await ReauthAsync(client, user.Access, new { password = Password });

        var blocked = await client.SendAsync(WithBearer(HttpMethod.Delete, "/api/v1/me", user.Access, reauth: reauth));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("account_has_active_services", await ErrorCode(blocked));
        Assert.Equal("ACTIVE", await ScalarAsync<string>("select status from app.users where id = @id", ("id", user.Id)));

        await SetServiceStatusAsync(serviceId, "COMPLETED");
        var done = await client.SendAsync(WithBearer(HttpMethod.Delete, "/api/v1/me", user.Access, reauth: reauth));
        Assert.Equal(HttpStatusCode.NoContent, done.StatusCode);
        // the project stays (retention), now owned by an anonymized user
        Assert.Equal(1, await ScalarAsync<long>("select count(*) from app.projects where client_id = @id", ("id", user.Id)));
    }

    [Fact]
    public async Task An_account_without_a_password_deletes_itself_with_a_mobile_code()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Base + "otp/request", new { mobile })).StatusCode);
        var code = factory.LastSms(mobile, "otp-sign-in")!.Data!["code"];
        var signUp = await client.PostAsJsonAsync(Base + "otp/verify", new { mobile, code, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" });
        Assert.Equal(HttpStatusCode.OK, signUp.StatusCode);
        var access = (await JsonOf(signUp)).GetProperty("accessToken").GetString()!;
        var me = await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", access)));
        _userIds.Add(me.GetProperty("id").GetGuid());

        // wrong code first, then the right one
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth/otp", access))).StatusCode);
        var reauthCode = factory.LastSms(mobile, "otp-reauth")!.Data!["code"];
        var wrong = reauthCode == "000000" ? "111111" : "000000";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { otpCode = wrong }))).StatusCode);
        var reauth = await ReauthAsync(client, access, new { otpCode = reauthCode });
        // the code works once
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { otpCode = reauthCode }))).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(WithBearer(HttpMethod.Delete, "/api/v1/me", access, reauth: reauth))).StatusCode);
        Assert.Equal(0, await ScalarAsync<long>("select count(*) from app.users where mobile_e164 = @m", ("m", mobile)));
        // the number can sign up again as a new account
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", access))).StatusCode);
    }

    [Fact]
    public async Task Sms_codes_follow_the_configured_length_for_sign_in_and_reauth()
    {
        // p11: the settings live in the database now (the configuration only seeds the first row)
        await using var restore = await PlatformSettingsDb.SetAsync(factory,
            "otp_code_length = 4, otp_template_en = 'Pin Code is: {code}', otp_template_ar = 'Pin Code is: {code}'");
        using var four = factory.WithWebHostBuilder(_ => { });
        using var client = four.CreateClient();
        var mobile = NewMobile();
        var request = await client.PostAsJsonAsync(Base + "otp/request", new { mobile });
        Assert.Equal(HttpStatusCode.Accepted, request.StatusCode);
        Assert.Equal(4, (await JsonOf(request)).GetProperty("codeLength").GetInt32());
        var sms = factory.LastSms(mobile, "otp-sign-in")!;
        var code = sms.Data!["code"];
        Assert.Equal(4, code.Length);
        Assert.Equal($"Pin Code is: {code}", sms.Text);

        var signUp = await client.PostAsJsonAsync(Base + "otp/verify", new { mobile, code, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" });
        Assert.Equal(HttpStatusCode.OK, signUp.StatusCode);
        var access = (await JsonOf(signUp)).GetProperty("accessToken").GetString()!;
        var me = await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", access)));
        _userIds.Add(me.GetProperty("id").GetGuid());

        var reauthRequest = await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth/otp", access));
        Assert.Equal(HttpStatusCode.OK, reauthRequest.StatusCode);
        Assert.Equal(4, (await JsonOf(reauthRequest)).GetProperty("codeLength").GetInt32());
        var reauthCode = factory.LastSms(mobile, "otp-reauth")!.Data!["code"];
        Assert.Equal(4, reauthCode.Length);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { otpCode = reauthCode }))).StatusCode);

        // with the row back at the configuration defaults the factory sends 6 digits (and the response says so)
        await PlatformSettingsDb.ResetAsync(factory);
        using var other = factory.CreateClient();
        var six = await other.PostAsJsonAsync(Base + "otp/request", new { mobile = NewMobile() });
        Assert.Equal(6, (await JsonOf(six)).GetProperty("codeLength").GetInt32());
    }

    [Fact]
    public async Task Reauth_code_dies_after_three_wrong_tries_and_a_new_code_works()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Base + "otp/request", new { mobile })).StatusCode);
        var signUp = await client.PostAsJsonAsync(Base + "otp/verify", new { mobile, code = factory.LastSms(mobile, "otp-sign-in")!.Data!["code"], clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" });
        Assert.Equal(HttpStatusCode.OK, signUp.StatusCode);
        var access = (await JsonOf(signUp)).GetProperty("accessToken").GetString()!;
        var me = await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", access)));
        _userIds.Add(me.GetProperty("id").GetGuid());

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth/otp", access))).StatusCode);
        var real = factory.LastSms(mobile, "otp-reauth")!.Data!["code"];
        var wrong = real == "000000" ? "111111" : "000000";
        Task<HttpResponseMessage> Try(string code) => client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { otpCode = code }));

        for (var i = 0; i < 2; i++)
        {
            var response = await Try(wrong);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var third = await Try(wrong);
        Assert.Equal(HttpStatusCode.BadRequest, third.StatusCode);
        Assert.Equal("otp_attempts_exceeded", await ErrorCode(third));
        var fourth = await Try(real);
        Assert.Equal(HttpStatusCode.BadRequest, fourth.StatusCode);
        Assert.Equal("otp_attempts_exceeded", await ErrorCode(fourth));

        // after the resend gap a new code works
        await ExecAsync("update app.otp_requests set created_at = created_at - interval '2 minutes' where destination = @m or user_id = @u", ("m", mobile), ("u", me.GetProperty("id").GetGuid()));
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth/otp", access))).StatusCode);
        var fresh = factory.LastSms(mobile, "otp-reauth")!.Data!["code"];
        Assert.Equal(HttpStatusCode.OK, (await Try(fresh)).StatusCode);
    }

    [Fact]
    public async Task Reauth_by_code_needs_a_confirmed_mobile()
    {
        using var client = factory.CreateClient();
        var user = await NewClientAsync(client);
        var response = await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth/otp", user.Access));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("no_confirmed_mobile", await ErrorCode(response));
    }

    // ---------------------------------------------------------------- PDPL export

    [Fact]
    public async Task Export_returns_the_callers_data_without_secrets()
    {
        using var client = factory.CreateClient();
        var user = await NewClientAsync(client, NewMobile());
        await SeedServiceAsync(user.Id, "SUBMITTED");

        var response = await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me/export", user.Access));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        var json = JsonDocument.Parse(text).RootElement;
        Assert.Equal(user.Email, json.GetProperty("profile").GetProperty("email").GetString());
        Assert.True(json.GetProperty("signIn").GetProperty("hasPassword").GetBoolean());
        Assert.Equal(1, json.GetProperty("consents").GetArrayLength());
        Assert.True(json.GetProperty("securityEvents").GetArrayLength() >= 1);
        var project = json.GetProperty("projects").EnumerateArray().Single();
        Assert.Equal(1, project.GetProperty("serviceCount").GetInt32());
        Assert.DoesNotContain("passwordHash", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(1, await ScalarAsync<long>("select count(*) from app.security_events where user_id = @id and event_type = 'DATA_EXPORTED'", ("id", user.Id)));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me/export")).StatusCode);
    }
}
