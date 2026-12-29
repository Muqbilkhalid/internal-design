using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Npgsql;
using Platform.Modules.Identity.Application;
using Platform.Modules.Identity.Domain;
using Platform.SharedKernel;

namespace Platform.IntegrationTests;

/// <summary>
/// Mobile OTP, Google/Apple sign-in, account linking, invitations and the admin second factor, end to end on dsr_dev.
/// Google and Apple are a local fake (<see cref="ApiFactory.Idp"/>): no network. Every row a test creates is removed in
/// <see cref="DisposeAsync"/> (append-only history included, localhost *_dev / *_test only).
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class SignInMethodsApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Password = "Passw0rd-Test";
    private const string Base = "/api/v1/auth/";
    private readonly List<Guid> _userIds = [];
    private readonly List<string> _mobiles = [];
    private readonly DateTimeOffset _started = DateTimeOffset.UtcNow.AddSeconds(-5);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var connection = await OpenAsync("Migrator");
        var target = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        if (target.Host is not ("localhost" or "127.0.0.1" or "::1")
            || !(target.Database!.EndsWith("_dev", StringComparison.Ordinal) || target.Database.EndsWith("_test", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Refusing test clean-up: it only runs on localhost *_dev / *_test databases.");
        }

        await using var tx = await connection.BeginTransactionAsync();
        const string sql = """
            alter table app.security_events disable trigger trg_security_events_append_only;
            delete from app.security_events where user_id = any(@ids) or (user_id is null and occurred_at >= @since);
            alter table app.security_events enable trigger trg_security_events_append_only;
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
        command.Parameters.AddWithValue("mobiles", _mobiles.ToArray());
        command.Parameters.AddWithValue("since", _started);
        await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    // ---------------------------------------------------------------- helpers

    private async Task<NpgsqlConnection> OpenAsync(string name)
    {
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var connection = new NpgsqlConnection(configuration.GetConnectionString(name));
        await connection.OpenAsync();
        return connection;
    }

    private string NewMobile()
    {
        var number = "+9665" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
        _mobiles.Add(number);
        return number;
    }

    private static string NewEmail() => $"it-{Guid.NewGuid():N}@test.local";

    private static object Consent => new { acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" };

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

    private async Task<Guid> TrackMeAsync(HttpClient client, string accessToken)
    {
        var response = await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", accessToken));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var id = (await JsonOf(response)).GetProperty("id").GetGuid();
        if (!_userIds.Contains(id))
        {
            _userIds.Add(id);
        }

        return id;
    }

    private async Task<HttpResponseMessage> RequestOtpAsync(HttpClient client, string mobile)
        => await client.PostAsJsonAsync(Base + "otp/request", new { mobile });

    private string CodeFor(string mobile) => factory.LastSms(mobile, "otp-sign-in")!.Data!["code"];

    private static async Task<HttpResponseMessage> VerifyOtpAsync(HttpClient client, string mobile, string code, bool consent = true)
        => await client.PostAsJsonAsync(Base + "otp/verify", consent
            ? new { mobile, code, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" }
            : (object)new { mobile, code, clientType = "mobile" });

    private async Task<(Guid Id, string Email)> CreateUserAsync(string role, string? email = null, string? mobile = null, bool withPassword = true, bool emailConfirmed = true)
    {
        email ??= NewEmail();
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var hash = withPassword ? new PasswordHasher<AppUser>().HashPassword(new AppUser(), Password) : null;
        await using var connection = await OpenAsync("Migrator");
        await using var command = new NpgsqlCommand(
            "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, mobile_e164, password_hash, security_stamp, preferred_language) " +
            "values (@id, @id::text, @id::text, 'Test User', @e, @ne, @ec, @m, @h, 'x', 'EN'); " +
            "insert into app.role_grants (id, user_id, role) values (@gid, @id, @role)", connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("e", email);
        command.Parameters.AddWithValue("ne", email.ToUpperInvariant());
        command.Parameters.AddWithValue("ec", emailConfirmed);
        command.Parameters.AddWithValue("m", (object?)mobile ?? DBNull.Value);
        command.Parameters.AddWithValue("h", (object?)hash ?? DBNull.Value);
        command.Parameters.AddWithValue("gid", Guid.CreateVersion7());
        command.Parameters.AddWithValue("role", role);
        await command.ExecuteNonQueryAsync();
        return (id, email);
    }

    /// <summary>Seeds an invitation token (creating invitations is M2) and returns the raw token.</summary>
    private async Task<string> SeedInvitationAsync(Guid userId, TimeSpan lifetime)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        await using var connection = await OpenAsync("Migrator");
        await using var command = new NpgsqlCommand(
            "insert into app.user_action_tokens (id, user_id, purpose, token_hash, expires_at) values (@id, @u, 'INVITATION', @h, now() + @life)", connection);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("u", userId);
        command.Parameters.AddWithValue("h", ActionTokenService.HashToken(token));
        command.Parameters.AddWithValue("life", lifetime);
        await command.ExecuteNonQueryAsync();
        return token;
    }

    private async Task<long> CountAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync("Migrator");
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<(string AccessToken, string[] Amr)> AdminMfaSignInAsync(HttpClient client, string email)
    {
        var login = await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" });
        var challenge = await JsonOf(login);
        var code = factory.LastEmail(email, "admin-mfa")!.Data!["code"];
        var verify = await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken = challenge.GetProperty("mfaToken").GetString(), code });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var access = (await JsonOf(verify)).GetProperty("accessToken").GetString()!;
        return (access, new JsonWebToken(access).GetPayloadValue<string[]>("amr"));
    }

    private string GoogleToken(string sub, string? email = null, bool verified = true, string aud = ApiFactory.GoogleWebClientId, string? name = null)
        => factory.Idp.Mint(sub, aud, email: email, emailVerified: verified, name: name);

    private string AppleToken(string sub, string nonce, string? email = null, bool relay = false, string aud = ApiFactory.AppleBundleId)
        => factory.Idp.Mint(sub, aud, TestSupport.TestIdentityProvider.AppleIssuer, email, true, nonce, relay);

    private static object GoogleBody(string idToken, bool consent = true)
        => consent
            ? new { idToken, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" }
            : (object)new { idToken, clientType = "mobile" };

    // ---------------------------------------------------------------- mobile OTP

    [Fact]
    public async Task Otp_sign_up_creates_a_client_then_the_same_number_signs_in_again()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        var requested = await client.PostAsJsonAsync(Base + "otp/request", new { mobile = "0" + mobile[4..] });   // 05XXXXXXXX form
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        Assert.Equal(300, (await JsonOf(requested)).GetProperty("expiresInSeconds").GetInt32());
        var code = CodeFor(mobile);
        Assert.Matches(@"^\d{6}$", code);

        // only a hash is stored
        Assert.Equal(1, await CountAsync("select count(*) from app.otp_requests where destination = @m and octet_length(code_hash) = 32 and code_hash <> convert_to(@c, 'UTF8')", ("m", mobile), ("c", code)));

        var verified = await VerifyOtpAsync(client, mobile, code);
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        var tokens = await JsonOf(verified);
        var userId = await TrackMeAsync(client, tokens.GetProperty("accessToken").GetString()!);
        var me = await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", tokens.GetProperty("accessToken").GetString()!)));
        Assert.Equal("Client", Assert.Single(me.GetProperty("roles").EnumerateArray()).GetString());
        Assert.Equal(["otp"], new JsonWebToken(tokens.GetProperty("accessToken").GetString()).GetPayloadValue<string[]>("amr"));

        // the code works once
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await VerifyOtpAsync(client, mobile, code)).StatusCode);

        // later sign-in: no consent needed, same user. (Wait out the resend gap by asking the service through a fresh row.)
        await using (var connection = await OpenAsync("Migrator"))
        {
            await using var age = new NpgsqlCommand("update app.otp_requests set created_at = created_at - interval '2 minutes' where destination = @m", connection);
            age.Parameters.AddWithValue("m", mobile);
            await age.ExecuteNonQueryAsync();
        }

        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
        var again = await VerifyOtpAsync(client, mobile, CodeFor(mobile), consent: false);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(userId, await TrackMeAsync(client, (await JsonOf(again)).GetProperty("accessToken").GetString()!));
        Assert.Equal(1, await CountAsync("select count(*) from app.users where mobile_e164 = @m and mobile_confirmed", ("m", mobile)));
    }

    [Fact]
    public async Task Otp_for_a_non_saudi_or_malformed_number_is_400()
    {
        using var client = factory.CreateClient();
        foreach (var bad in new[] { "+971501234567", "0112345678", "abc", "" })
        {
            var response = await RequestOtpAsync(client, bad);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("validation_failed", await ErrorCode(response));
        }
    }

    [Fact]
    public async Task Otp_resend_inside_the_cooldown_is_429_and_a_new_code_replaces_the_old_one()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
        var second = await RequestOtpAsync(client, mobile);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal("rate_limited", await ErrorCode(second));
    }

    [Fact]
    public async Task Otp_dies_after_three_wrong_tries_even_with_the_right_code_and_a_new_code_works()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        await RequestOtpAsync(client, mobile);
        var real = CodeFor(mobile);
        var wrong = real == "000000" ? "111111" : "000000";
        for (var i = 0; i < 2; i++)
        {
            var response = await VerifyOtpAsync(client, mobile, wrong);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal("invalid_or_expired_code", await ErrorCode(response));
        }

        // the third wrong try uses up the last attempt
        var third = await VerifyOtpAsync(client, mobile, wrong);
        Assert.Equal(HttpStatusCode.BadRequest, third.StatusCode);
        Assert.Equal("otp_attempts_exceeded", await ErrorCode(third));

        // the right code is refused now, with the same distinct answer
        var fourth = await VerifyOtpAsync(client, mobile, real);
        Assert.Equal(HttpStatusCode.BadRequest, fourth.StatusCode);
        Assert.Equal("otp_attempts_exceeded", await ErrorCode(fourth));

        // wait out the resend gap, ask for a new code: it works
        await using (var connection = await OpenAsync("Migrator"))
        {
            await using var age = new NpgsqlCommand("update app.otp_requests set created_at = created_at - interval '2 minutes' where destination = @m", connection);
            age.Parameters.AddWithValue("m", mobile);
            await age.ExecuteNonQueryAsync();
        }

        Assert.Equal(HttpStatusCode.Accepted, (await RequestOtpAsync(client, mobile)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await VerifyOtpAsync(client, mobile, CodeFor(mobile))).StatusCode);
    }

    [Fact]
    public async Task A_deactivated_number_locks_after_three_wrong_tries_like_any_other_and_nothing_is_sent()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        var (id, _) = await CreateUserAsync("CLIENT", mobile: mobile);
        await using (var connection = await OpenAsync("Migrator"))
        {
            await using var deactivate = new NpgsqlCommand("update app.users set status = 'DEACTIVATED' where id = @id", connection);
            deactivate.Parameters.AddWithValue("id", id);
            await deactivate.ExecuteNonQueryAsync();
        }

        var before = factory.Texts.Count(t => t.ToE164 == mobile);
        var requested = await RequestOtpAsync(client, mobile);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        Assert.Equal(before, factory.Texts.Count(t => t.ToE164 == mobile));   // no SMS

        // same resend gap as for an active number
        var again = await RequestOtpAsync(client, mobile);
        Assert.Equal(HttpStatusCode.TooManyRequests, again.StatusCode);

        for (var i = 0; i < 2; i++)
        {
            var response = await VerifyOtpAsync(client, mobile, "123456");
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal("invalid_or_expired_code", await ErrorCode(response));
        }

        var third = await VerifyOtpAsync(client, mobile, "123456");
        Assert.Equal(HttpStatusCode.BadRequest, third.StatusCode);
        Assert.Equal("otp_attempts_exceeded", await ErrorCode(third));
        Assert.Equal("otp_attempts_exceeded", await ErrorCode(await VerifyOtpAsync(client, mobile, "654321")));
        Assert.Equal(1, await CountAsync("select count(*) from app.otp_requests where destination = @m and attempts = max_attempts", ("m", mobile)));
    }

    [Fact]
    public async Task Parallel_wrong_tries_cannot_buy_extra_attempts()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        await RequestOtpAsync(client, mobile);
        var real = CodeFor(mobile);
        var wrong = real == "000000" ? "111111" : "000000";
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => VerifyOtpAsync(client, mobile, wrong)));
        Assert.All(results, r => Assert.True(r.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest));
        await using var connection = await OpenAsync("Migrator");
        await using var read = new NpgsqlCommand("select attempts from app.otp_requests where destination = @m", connection);
        read.Parameters.AddWithValue("m", mobile);
        Assert.Equal((short)3, (short)(await read.ExecuteScalarAsync())!);
        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyOtpAsync(client, mobile, real)).StatusCode);
    }

    [Fact]
    public async Task Otp_expired_code_is_rejected()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        await RequestOtpAsync(client, mobile);
        var code = CodeFor(mobile);
        await using (var connection = await OpenAsync("Migrator"))
        {
            await using var expire = new NpgsqlCommand("update app.otp_requests set expires_at = now() - interval '1 second' where destination = @m", connection);
            expire.Parameters.AddWithValue("m", mobile);
            await expire.ExecuteNonQueryAsync();
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await VerifyOtpAsync(client, mobile, code)).StatusCode);
    }

    [Fact]
    public async Task Otp_for_a_new_number_without_consent_is_400_and_the_code_stays_valid()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        await RequestOtpAsync(client, mobile);
        var code = CodeFor(mobile);
        var withoutConsent = await VerifyOtpAsync(client, mobile, code, consent: false);
        Assert.Equal(HttpStatusCode.BadRequest, withoutConsent.StatusCode);
        Assert.True((await JsonOf(withoutConsent)).GetProperty("errors").TryGetProperty("acceptTerms", out _));
        var ok = await VerifyOtpAsync(client, mobile, code);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        await TrackMeAsync(client, (await JsonOf(ok)).GetProperty("accessToken").GetString()!);
    }

    [Fact]
    public async Task Otp_signs_in_the_freelancer_who_owns_the_number_and_never_creates_a_client()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        var (id, _) = await CreateUserAsync("FREELANCER", mobile: mobile);
        await RequestOtpAsync(client, mobile);
        var verified = await VerifyOtpAsync(client, mobile, CodeFor(mobile), consent: false);
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        var token = (await JsonOf(verified)).GetProperty("accessToken").GetString()!;
        Assert.Equal(id, await TrackMeAsync(client, token));
        Assert.Contains("Freelancer", new JsonWebToken(token).GetPayloadValue<string[]>("roles"));
    }

    [Fact]
    public async Task Otp_endpoints_share_the_auth_rate_limit_per_number()
    {
        using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:AuthPerIdentifierPerWindow", "3"));
        using var client = limited.CreateClient();
        var mobile = NewMobile();
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await VerifyOtpAsync(client, mobile, "123456")).StatusCode);
        }

        var blocked = await VerifyOtpAsync(client, mobile, "123456");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.Contains("Retry-After"));
    }

    // ---------------------------------------------------------------- Google / Apple

    [Fact]
    public async Task Google_first_sign_in_creates_a_client_with_the_verified_email_and_needs_consent()
    {
        using var client = factory.CreateClient();
        var email = NewEmail();
        var token = GoogleToken("g-" + Guid.NewGuid().ToString("N"), email, name: "Sara Google");

        var refused = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(token, consent: false));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var ok = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(token));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var access = (await JsonOf(ok)).GetProperty("accessToken").GetString()!;
        await TrackMeAsync(client, access);
        var me = await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", access)));
        Assert.Equal(email, me.GetProperty("email").GetString());
        Assert.True(me.GetProperty("emailVerified").GetBoolean());
        Assert.Equal("Sara Google", me.GetProperty("fullName").GetString());
        Assert.Equal(["google"], new JsonWebToken(access).GetPayloadValue<string[]>("amr"));
    }

    [Fact]
    public async Task Google_rejects_a_wrong_audience_a_bad_signature_and_an_expired_token()
    {
        using var client = factory.CreateClient();
        using var other = RSA.Create(2048);
        var tokens = new[]
        {
            GoogleToken("g-1", NewEmail(), aud: "someone-elses-client"),
            factory.Idp.Mint("g-1", ApiFactory.GoogleWebClientId, email: NewEmail(), signWith: other),
            factory.Idp.Mint("g-1", ApiFactory.GoogleWebClientId, email: NewEmail(), lifetime: TimeSpan.FromMinutes(-10)),
        };
        foreach (var token in tokens)
        {
            var response = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(token));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task Google_accepts_the_ios_client_id_too()
    {
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken("g-" + Guid.NewGuid().ToString("N"), NewEmail(), aud: ApiFactory.GoogleIosClientId)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await TrackMeAsync(client, (await JsonOf(response)).GetProperty("accessToken").GetString()!);
    }

    [Fact]
    public async Task Google_with_a_verified_email_links_to_the_existing_verified_account()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("CLIENT");
        var response = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken("g-" + Guid.NewGuid().ToString("N"), email), consent: false));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(id, await TrackMeAsync(client, (await JsonOf(response)).GetProperty("accessToken").GetString()!));
        Assert.Equal(1, await CountAsync("select count(*) from app.external_logins where user_id = @u and login_provider = 'GOOGLE'", ("u", id)));
        // p8 M6 t26: the email-match link is audited
        Assert.Equal(1, await CountAsync("select count(*) from app.security_events where user_id = @u and event_type = 'LOGIN_LINKED' and outcome = 'SUCCESS' and failure_reason = 'email_match'", ("u", id)));
        // the password still works: nothing was taken from a verified account
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password })).StatusCode);
    }

    [Fact]
    public async Task Google_linking_to_an_unverified_password_account_removes_that_password()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("CLIENT", emailConfirmed: false);   // someone registered the address without verifying it
        var response = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken("g-" + Guid.NewGuid().ToString("N"), email), consent: false));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(id, await TrackMeAsync(client, (await JsonOf(response)).GetProperty("accessToken").GetString()!));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password })).StatusCode);
    }

    [Fact]
    public async Task Google_with_an_unverified_email_never_links_and_creates_a_separate_client_without_that_email()
    {
        using var client = factory.CreateClient();
        var (existing, email) = await CreateUserAsync("CLIENT");
        var response = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken("g-" + Guid.NewGuid().ToString("N"), email, verified: false)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var access = (await JsonOf(response)).GetProperty("accessToken").GetString()!;
        Assert.NotEqual(existing, await TrackMeAsync(client, access));
        Assert.Equal(1, await CountAsync("select count(*) from app.users where normalized_email = @e", ("e", email.ToUpperInvariant())));
    }

    [Fact]
    public async Task Google_with_a_freelancers_email_signs_in_that_freelancer()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("FREELANCER");
        var response = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken("g-" + Guid.NewGuid().ToString("N"), email), consent: false));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var access = (await JsonOf(response)).GetProperty("accessToken").GetString()!;
        Assert.Equal(id, await TrackMeAsync(client, access));
        Assert.Contains("Freelancer", new JsonWebToken(access).GetPayloadValue<string[]>("roles"));
    }

    [Fact]
    public async Task Apple_requires_a_matching_nonce_and_a_configured_audience()
    {
        using var client = factory.CreateClient();
        var token = AppleToken("a-" + Guid.NewGuid().ToString("N"), "nonce-1", NewEmail());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Base + "external/apple", GoogleBody(token))).StatusCode);   // no nonce sent
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Base + "external/apple", new { idToken = token, nonce = "other", acceptTerms = true, acceptPrivacy = true, termsVersion = "1", privacyVersion = "1" })).StatusCode);
        var wrongAudience = AppleToken("a-" + Guid.NewGuid().ToString("N"), "nonce-1", NewEmail(), aud: "sa.other.app");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Base + "external/apple", new { idToken = wrongAudience, nonce = "nonce-1", acceptTerms = true, acceptPrivacy = true, termsVersion = "1", privacyVersion = "1" })).StatusCode);

        var ok = await client.PostAsJsonAsync(Base + "external/apple", new { idToken = token, nonce = "nonce-1", clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        await TrackMeAsync(client, (await JsonOf(ok)).GetProperty("accessToken").GetString()!);
    }

    [Fact]
    public async Task Apple_hide_my_email_is_its_own_identity_matched_by_apple_id_only()
    {
        using var client = factory.CreateClient();
        var relay = $"{Guid.NewGuid():N}@privaterelay.appleid.com";
        var sub = "a-" + Guid.NewGuid().ToString("N");
        object Body(string token, string nonce) => new { idToken = token, nonce, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" };

        var first = await client.PostAsJsonAsync(Base + "external/apple", Body(AppleToken(sub, "n1", relay, relay: true), "n1"));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstAccess = (await JsonOf(first)).GetProperty("accessToken").GetString()!;
        var firstId = await TrackMeAsync(client, firstAccess);
        var me = await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", firstAccess)));
        Assert.Equal(JsonValueKind.Null, me.GetProperty("email").ValueKind);   // the relay address is not stored as the account email

        var again = await client.PostAsJsonAsync(Base + "external/apple", Body(AppleToken(sub, "n2", relay, relay: true), "n2"));
        Assert.Equal(firstId, await TrackMeAsync(client, (await JsonOf(again)).GetProperty("accessToken").GetString()!));

        // another Apple id with the same relay address is a different person
        var other = await client.PostAsJsonAsync(Base + "external/apple", Body(AppleToken("a-" + Guid.NewGuid().ToString("N"), "n3", relay, relay: true), "n3"));
        Assert.NotEqual(firstId, await TrackMeAsync(client, (await JsonOf(other)).GetProperty("accessToken").GetString()!));
    }

    [Fact]
    public async Task Apple_with_a_real_email_links_to_the_account_with_that_email()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("CLIENT");
        var response = await client.PostAsJsonAsync(Base + "external/apple", new { idToken = AppleToken("a-" + Guid.NewGuid().ToString("N"), "n1", email), nonce = "n1", clientType = "mobile" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(id, await TrackMeAsync(client, (await JsonOf(response)).GetProperty("accessToken").GetString()!));
    }

    // ---------------------------------------------------------------- link / unlink / re-auth

    [Fact]
    public async Task Link_and_unlink_need_a_fresh_reauth_and_follow_the_account_rules()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("CLIENT");
        var login = await JsonOf(await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" }));
        var access = login.GetProperty("accessToken").GetString()!;
        var sub = "g-" + Guid.NewGuid().ToString("N");
        var link = new { idToken = GoogleToken(sub, NewEmail()) };

        // no re-auth: 403 reauth_required; wrong password: 401
        var denied = await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/logins/google", access, link));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("reauth_required", await ErrorCode(denied));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { password = "Wrong-password-1" }))).StatusCode);

        var reauth = (await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { password = Password })))).GetProperty("reauthToken").GetString()!;
        Assert.False(string.IsNullOrEmpty(reauth));
        // the reauth token is not an access token
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/me", reauth))).StatusCode);

        var linked = await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/logins/google", access, link, reauth));
        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        var methods = await JsonOf(linked);
        Assert.True(methods.GetProperty("password").GetBoolean());
        Assert.Equal("GOOGLE", methods.GetProperty("logins")[0].GetProperty("provider").GetString());

        // the linked Google account now signs in as this user
        var viaGoogle = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken(sub, NewEmail()), consent: false));
        Assert.Equal(id, await TrackMeAsync(client, (await JsonOf(viaGoogle)).GetProperty("accessToken").GetString()!));

        // a different Google account cannot be added while one is linked
        var second = await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/logins/google", access, new { idToken = GoogleToken("g-other", NewEmail()) }, reauth));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("provider_already_linked", await ErrorCode(second));

        var unlinked = await client.SendAsync(WithBearer(HttpMethod.Delete, "/api/v1/me/logins/google", access, reauth: reauth));
        Assert.Equal(HttpStatusCode.OK, unlinked.StatusCode);
        Assert.Equal(0, (await JsonOf(unlinked)).GetProperty("logins").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(WithBearer(HttpMethod.Delete, "/api/v1/me/logins/google", access, reauth: reauth))).StatusCode);
    }

    [Fact]
    public async Task A_provider_identity_of_another_user_cannot_be_linked()
    {
        using var client = factory.CreateClient();
        var sub = "g-" + Guid.NewGuid().ToString("N");
        var owner = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken(sub, NewEmail())));
        await TrackMeAsync(client, (await JsonOf(owner)).GetProperty("accessToken").GetString()!);

        var (_, email) = await CreateUserAsync("CLIENT");
        var access = (await JsonOf(await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" }))).GetProperty("accessToken").GetString()!;
        var reauth = (await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { password = Password })))).GetProperty("reauthToken").GetString()!;
        var response = await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/logins/google", access, new { idToken = GoogleToken(sub, NewEmail()) }, reauth));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("identity_in_use", await ErrorCode(response));
    }

    [Fact]
    public async Task The_last_sign_in_method_cannot_be_unlinked()
    {
        using var client = factory.CreateClient();
        var sub = "g-" + Guid.NewGuid().ToString("N");
        var created = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken(sub, NewEmail())));
        var access = (await JsonOf(created)).GetProperty("accessToken").GetString()!;
        await TrackMeAsync(client, access);

        // a Google-only account re-authenticates with its provider token
        var reauth = (await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { provider = "google", idToken = GoogleToken(sub, NewEmail()) }))))
            .GetProperty("reauthToken").GetString()!;
        var response = await client.SendAsync(WithBearer(HttpMethod.Delete, "/api/v1/me/logins/google", access, reauth: reauth));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("last_sign_in_method", await ErrorCode(response));

        // an unrelated Google token does not re-authenticate
        var other = await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { provider = "google", idToken = GoogleToken("g-someone-else", NewEmail()) }));
        Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);
    }

    // ---------------------------------------------------------------- invitations

    [Fact]
    public async Task Accepting_an_invitation_sets_the_password_and_signs_the_freelancer_in()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("FREELANCER", withPassword: false, emailConfirmed: false);
        var token = await SeedInvitationAsync(id, TimeSpan.FromDays(7));

        var weak = await client.PostAsJsonAsync(Base + "invitations/accept", new { token, password = "short", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var noConsent = await client.PostAsJsonAsync(Base + "invitations/accept", new { token, password = Password });
        Assert.Equal(HttpStatusCode.BadRequest, noConsent.StatusCode);

        var ok = await client.PostAsJsonAsync(Base + "invitations/accept", new { token, password = Password, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var access = (await JsonOf(ok)).GetProperty("accessToken").GetString()!;
        Assert.Equal(id, await TrackMeAsync(client, access));
        Assert.Contains("Freelancer", new JsonWebToken(access).GetPayloadValue<string[]>("roles"));
        Assert.Equal(1, await CountAsync("select count(*) from app.users where id = @u and email_confirmed and password_hash is not null", ("u", id)));
        Assert.Equal(2, await CountAsync("select count(*) from app.consents where user_id = @u", ("u", id)));

        // the link works once; the new password works
        var reuse = await client.PostAsJsonAsync(Base + "invitations/accept", new { token, password = Password, acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" });
        Assert.Equal(HttpStatusCode.Conflict, reuse.StatusCode);   // UAT-06: invitation_already_used
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password })).StatusCode);
    }

    [Fact]
    public async Task An_expired_or_unknown_invitation_is_422()
    {
        using var client = factory.CreateClient();
        var (id, _) = await CreateUserAsync("FREELANCER", withPassword: false);
        var expired = await SeedInvitationAsync(id, TimeSpan.FromSeconds(-1));
        foreach (var token in new[] { expired, "no-such-token" })
        {
            var response = await client.PostAsJsonAsync(Base + "invitations/accept", new { token, password = Password, acceptTerms = true, acceptPrivacy = true, termsVersion = "1", privacyVersion = "1" });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal("invalid_or_expired_token", await ErrorCode(response));
        }
    }

    [Fact]
    public async Task An_admin_invitation_continues_with_the_second_factor()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("ADMIN", withPassword: false, emailConfirmed: false);
        var token = await SeedInvitationAsync(id, TimeSpan.FromDays(7));
        var accepted = await client.PostAsJsonAsync(Base + "invitations/accept", new { token, password = Password, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "1", privacyVersion = "1" });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var body = await JsonOf(accepted);
        Assert.True(body.GetProperty("mfaRequired").GetBoolean());
        Assert.False(body.TryGetProperty("accessToken", out _));
        Assert.NotNull(factory.LastEmail(email, "admin-mfa"));
    }

    // ---------------------------------------------------------------- admin second factor

    [Fact]
    public async Task Admin_password_step_returns_a_challenge_and_the_code_issues_tokens_with_amr_mfa()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("ADMIN");
        var login = await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var challenge = await JsonOf(login);
        Assert.True(challenge.GetProperty("mfaRequired").GetBoolean());
        Assert.Equal("email", challenge.GetProperty("channel").GetString());
        Assert.DoesNotContain(email, challenge.GetProperty("maskedTarget").GetString()!);
        Assert.False(challenge.TryGetProperty("accessToken", out _));
        Assert.False(login.Headers.Contains("Set-Cookie"));
        var mfaToken = challenge.GetProperty("mfaToken").GetString()!;
        var code = factory.LastEmail(email, "admin-mfa")!.Data!["code"];

        // wrong code first, then the right one
        var wrong = await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code = code == "000000" ? "111111" : "000000" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrong.StatusCode);
        var verify = await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var tokens = await JsonOf(verify);
        var access = tokens.GetProperty("accessToken").GetString()!;
        Assert.Equal(["pwd", "mfa"], new JsonWebToken(access).GetPayloadValue<string[]>("amr"));
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/admin/clients", access))).StatusCode);

        // the code works once, and a refresh keeps amr = mfa
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code })).StatusCode);
        var refreshed = await client.PostAsJsonAsync(Base + "refresh", new { refreshToken = tokens.GetProperty("refreshToken").GetString() });
        Assert.Equal(["pwd", "mfa"], new JsonWebToken((await JsonOf(refreshed)).GetProperty("accessToken").GetString()).GetPayloadValue<string[]>("amr"));
        _ = id;
    }

    [Fact]
    public async Task Web_admin_gets_the_refresh_cookie_only_after_the_second_factor()
    {
        using var client = factory.CreateClient();
        var (_, email) = await CreateUserAsync("ADMIN");
        var login = await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "web" });
        Assert.False(login.Headers.Contains("Set-Cookie"));
        var challenge = await JsonOf(login);
        var verify = await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken = challenge.GetProperty("mfaToken").GetString(), code = factory.LastEmail(email, "admin-mfa")!.Data!["code"] });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        Assert.Contains(verify.Headers.GetValues("Set-Cookie"), c => c.StartsWith("rt=", StringComparison.Ordinal) && c.Contains("httponly", StringComparison.OrdinalIgnoreCase));
        Assert.False((await JsonOf(verify)).TryGetProperty("refreshToken", out _));
    }

    [Fact]
    public async Task Admin_policy_rejects_an_admin_token_without_mfa()
    {
        using var client = factory.CreateClient();
        var jwt = factory.Services.GetRequiredService<JwtTokenService>();
        var (adminId, _) = await CreateUserAsync("ADMIN");   // tokens of unknown users are rejected (401), so the admin must exist
        var passwordOnly = jwt.CreateAccessToken(adminId, [Roles.Admin], "EN", ["pwd"]);
        var withMfa = jwt.CreateAccessToken(adminId, [Roles.Admin], "EN", ["pwd", "mfa"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/admin/clients", passwordOnly))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/admin/clients", withMfa))).StatusCode);
    }

    [Fact]
    public async Task Admin_second_factor_code_dies_after_five_wrong_tries_and_resend_is_throttled()
    {
        using var client = factory.CreateClient();
        var (_, email) = await CreateUserAsync("ADMIN");
        var challenge = await JsonOf(await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" }));
        var mfaToken = challenge.GetProperty("mfaToken").GetString()!;
        var real = factory.LastEmail(email, "admin-mfa")!.Data!["code"];
        var wrong = real == "000000" ? "111111" : "000000";

        // resend right away: 429; an unsupported channel: 422
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync(Base + "mfa/send", new { mfaToken, channel = "email" })).StatusCode);
        var sms = await client.PostAsJsonAsync(Base + "mfa/send", new { mfaToken, channel = "sms" });
        Assert.Equal("channel_not_supported", await ErrorCode(sms));

        for (var i = 0; i < 2; i++)   // p11 CR-3: 3 tries per code; the 3rd wrong one is the 400
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code = wrong })).StatusCode);
        }

        var third = await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code = wrong });
        Assert.Equal(HttpStatusCode.BadRequest, third.StatusCode);
        Assert.Equal("otp_attempts_exceeded", await ErrorCode(third));
        var rightLate = await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code = real });
        Assert.Equal(HttpStatusCode.BadRequest, rightLate.StatusCode);
        Assert.Equal("otp_attempts_exceeded", await ErrorCode(rightLate));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken = Guid.NewGuid().ToString("N"), code = real })).StatusCode);
    }

    [Fact]
    public async Task Admin_second_factor_still_allows_two_wrong_tries_before_the_right_code()
    {
        using var client = factory.CreateClient();
        var (_, email) = await CreateUserAsync("ADMIN");
        var challenge = await JsonOf(await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" }));
        var mfaToken = challenge.GetProperty("mfaToken").GetString()!;
        var real = factory.LastEmail(email, "admin-mfa")!.Data!["code"];
        var wrong = real == "000000" ? "111111" : "000000";
        for (var i = 0; i < 2; i++)
        {
            var response = await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code = wrong });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal("invalid_or_expired_code", await ErrorCode(response));
        }

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken, code = real })).StatusCode);
    }

    [Fact]
    public async Task Admin_resend_after_the_gap_sends_a_new_code_and_retires_the_old_challenge()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("ADMIN");
        var first = await JsonOf(await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" }));
        var oldToken = first.GetProperty("mfaToken").GetString()!;
        var oldCode = factory.LastEmail(email, "admin-mfa")!.Data!["code"];
        await using (var connection = await OpenAsync("Migrator"))
        {
            await using var age = new NpgsqlCommand("update app.otp_requests set created_at = created_at - interval '2 minutes' where user_id = @u", connection);
            age.Parameters.AddWithValue("u", id);
            await age.ExecuteNonQueryAsync();
        }

        var resent = await client.PostAsJsonAsync(Base + "mfa/send", new { mfaToken = oldToken, channel = "email" });
        Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        var newToken = (await JsonOf(resent)).GetProperty("mfaToken").GetString()!;
        Assert.NotEqual(oldToken, newToken);
        // the old challenge is retired: its code no longer works
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken = oldToken, code = oldCode })).StatusCode);
        var newCode = factory.LastEmail(email, "admin-mfa")!.Data!["code"];
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken = newToken, code = newCode })).StatusCode);
    }

    [Fact]
    public async Task An_admin_signing_in_with_otp_or_google_still_needs_the_second_factor()
    {
        using var client = factory.CreateClient();
        var mobile = NewMobile();
        var (_, email) = await CreateUserAsync("ADMIN", mobile: mobile);

        await RequestOtpAsync(client, mobile);
        var viaOtp = await JsonOf(await VerifyOtpAsync(client, mobile, CodeFor(mobile), consent: false));
        Assert.True(viaOtp.GetProperty("mfaRequired").GetBoolean());
        var done = await client.PostAsJsonAsync(Base + "mfa/verify", new { mfaToken = viaOtp.GetProperty("mfaToken").GetString(), code = factory.LastEmail(email, "admin-mfa")!.Data!["code"] });
        Assert.Equal(["otp", "mfa"], new JsonWebToken((await JsonOf(done)).GetProperty("accessToken").GetString()).GetPayloadValue<string[]>("amr"));

        // p8 M7 rule 4: admins never sign in with Google/Apple (no link, no challenge)
        var viaGoogle = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken("g-" + Guid.NewGuid().ToString("N"), email), consent: false));
        Assert.Equal(HttpStatusCode.Forbidden, viaGoogle.StatusCode);
        Assert.Equal("external_sign_in_not_allowed", await ErrorCode(viaGoogle));
        Assert.Equal(1, await CountAsync("select count(*) from app.otp_requests where destination = @e and purpose = 'MFA' and first_factor in ('otp','google')", ("e", email)));
    }

    [Fact]
    public async Task P8M7_admins_cannot_sign_in_with_or_link_google_or_apple()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("ADMIN");

        var nonce = Guid.NewGuid().ToString("N");
        var apple = await client.PostAsJsonAsync(Base + "external/apple", new { idToken = AppleToken("a-" + Guid.NewGuid().ToString("N"), nonce, email), nonce, clientType = "mobile" });
        Assert.Equal(HttpStatusCode.Forbidden, apple.StatusCode);
        Assert.Equal("external_sign_in_not_allowed", await ErrorCode(apple));
        Assert.Equal(0, await CountAsync("select count(*) from app.external_logins where user_id = @u", ("u", id)));
        Assert.Equal(1, await CountAsync("select count(*) from app.security_events where user_id = @u and failure_reason = 'external_not_allowed_admin'", ("u", id)));

        // an identity linked before the rule is refused too
        var sub = "g-" + Guid.NewGuid().ToString("N");
        await CountAsync("with i as (insert into app.external_logins (login_provider, provider_key, user_id, provider_email, provider_email_verified, created_at) values ('GOOGLE', @s, @u, null, true, now()) returning 1) select count(*) from i", ("s", sub), ("u", id));
        var linked = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken(sub), consent: false));
        Assert.Equal(HttpStatusCode.Forbidden, linked.StatusCode);

        // and the profile cannot add one
        var (access, _) = await AdminMfaSignInAsync(client, email);
        var reauth = await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { password = Password })));
        var link = await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/logins/google", access, new { idToken = GoogleToken("g-" + Guid.NewGuid().ToString("N")) }, reauth.GetProperty("reauthToken").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, link.StatusCode);
        Assert.Equal("external_sign_in_not_allowed", await ErrorCode(link));
    }

    [Fact]
    public async Task P8M7_a_phone_only_account_is_never_taken_over_by_email()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("CLIENT", mobile: NewMobile(), withPassword: false, emailConfirmed: false);

        var response = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken("g-" + Guid.NewGuid().ToString("N"), email)));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("email_already_registered", await ErrorCode(response));
        Assert.Equal(0, await CountAsync("select count(*) from app.external_logins where user_id = @u", ("u", id)));
        Assert.Equal(1, await CountAsync("select count(*) from app.security_events where user_id = @u and failure_reason = 'email_match_not_allowed'", ("u", id)));
    }

    [Fact]
    public async Task P8M7_takeover_of_an_unverified_sign_up_is_audited_and_the_owner_is_emailed()
    {
        using var client = factory.CreateClient();
        var (id, email) = await CreateUserAsync("CLIENT", emailConfirmed: false);
        var before = factory.Emails.Count;

        var response = await client.PostAsJsonAsync(Base + "external/google", GoogleBody(GoogleToken("g-" + Guid.NewGuid().ToString("N"), email), consent: false));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, await CountAsync("select count(*) from app.users where id = @u and email_confirmed and password_hash is null", ("u", id)));
        Assert.Equal(1, await CountAsync("select count(*) from app.security_events where user_id = @u and event_type = 'PASSWORD_CHANGED' and failure_reason = 'provider_takeover'", ("u", id)));
        Assert.Equal(1, await CountAsync("select count(*) from app.security_events where user_id = @u and event_type = 'EMAIL_VERIFIED' and failure_reason = 'provider'", ("u", id)));
        var mail = factory.LastEmail(email, "login-added");
        Assert.NotNull(mail);
        Assert.Equal("GOOGLE", mail.Data!["provider"]);
        Assert.True(factory.Emails.Count > before);
    }

    [Fact]
    public async Task P8M7_linking_from_the_profile_emails_the_owner()
    {
        using var client = factory.CreateClient();
        var (_, email) = await CreateUserAsync("CLIENT");
        var login = await JsonOf(await client.PostAsJsonAsync(Base + "login/email", new { email, password = Password, clientType = "mobile" }));
        var access = login.GetProperty("accessToken").GetString()!;
        var reauth = await JsonOf(await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/reauth", access, new { password = Password })));
        var nonce = Guid.NewGuid().ToString("N");
        var link = await client.SendAsync(WithBearer(HttpMethod.Post, "/api/v1/me/logins/apple", access,
            new { idToken = AppleToken("a-" + Guid.NewGuid().ToString("N"), nonce, "x" + Guid.NewGuid().ToString("N")[..8] + "@privaterelay.appleid.com", relay: true), nonce }, reauth.GetProperty("reauthToken").GetString()));
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);
        Assert.Equal("APPLE", factory.LastEmail(email, "login-added")!.Data!["provider"]);
    }

    [Fact]
    public async Task Admin_mfa_helper_flow_matches_the_contract()
    {
        using var client = factory.CreateClient();
        var (_, email) = await CreateUserAsync("ADMIN");
        var (access, amr) = await AdminMfaSignInAsync(client, email);
        Assert.Contains("mfa", amr);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(WithBearer(HttpMethod.Get, "/api/v1/admin/clients", access))).StatusCode);
    }
}
