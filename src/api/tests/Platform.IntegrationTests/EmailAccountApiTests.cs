using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.SharedKernel;

namespace Platform.IntegrationTests;

/// <summary>
/// B1 M1 t1 flows through the real pipeline on dsr_dev: email verification (link and code), resend, password reset,
/// the web refresh cookie, marketing consent and the auth rate limits. Emails are captured by <see cref="ApiFactory"/>.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class EmailAccountApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Password = "Passw0rd-Test";
    private readonly List<Guid> _userIds = [];
    private readonly DateTimeOffset _started = DateTimeOffset.UtcNow.AddSeconds(-5);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var connection = await OpenAsync();
        var target = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        if (target.Host is not ("localhost" or "127.0.0.1" or "::1")
            || !(target.Database!.EndsWith("_dev", StringComparison.Ordinal) || target.Database.EndsWith("_test", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Refusing test clean-up: only on localhost *_dev / *_test databases.");
        }

        await using var tx = await connection.BeginTransactionAsync();
        const string sql = """
            alter table app.security_events disable trigger trg_security_events_append_only;
            delete from app.security_events where user_id = any(@ids) or (user_id is null and occurred_at >= @since);
            alter table app.security_events enable trigger trg_security_events_append_only;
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

    private static object Body(string email, string? clientType = null, bool marketing = false) => new
    {
        fullName = "Test Client",
        email,
        password = Password,
        preferredLanguage = "EN",
        clientType,
        acceptTerms = true,
        acceptPrivacy = true,
        termsVersion = "2026-12",
        privacyVersion = "2026-12",
        marketingOptIn = marketing,
    };

    /// <summary>
    /// Signs up. p8 M7: sign-up returns no tokens; with <paramref name="verify"/> the emailed code is sent with a client type
    /// (default mobile), which signs in: <c>Tokens</c>/<c>Response</c> are then those of the verify call.
    /// </summary>
    private async Task<(string Email, Guid Id, JsonElement Tokens, HttpResponseMessage Response)> RegisterAsync(HttpClient client, string? clientType = null, bool marketing = false, bool verify = true)
    {
        var email = NewEmail();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register/email", Body(email, clientType, marketing));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("verificationRequired").GetBoolean());
        Assert.False(body.TryGetProperty("accessToken", out _));
        var id = Guid.Parse(await ScalarAsync("select id from app.users where normalized_email = @e", ("e", email.ToUpperInvariant())));
        _userIds.Add(id);
        if (!verify)
        {
            return (email, id, body, response);
        }

        var verified = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email, code = await CodeOfAsync(factory, email), clientType = clientType ?? "mobile" });
        Assert.True(verified.StatusCode == HttpStatusCode.OK, await verified.Content.ReadAsStringAsync());
        return (email, id, await verified.Content.ReadFromJsonAsync<JsonElement>(), verified);
    }

    private static async Task<JsonElement> GetMeAsync(HttpClient client, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<string> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return Convert.ToString(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
    }

    /// <summary>Makes the account's tokens older than the 60 s resend gap (the clock cannot be moved in a running host).</summary>
    private async Task AgeTokensAsync(Guid userId)
        => await ScalarAsync("update app.user_action_tokens set created_at = created_at - interval '5 minutes' where user_id = @id", ("id", userId));

    private static async Task<string> CodeOfAsync(ApiFactory f, string email) => await Task.FromResult(f.LastEmail(email, "email-verification")!.Data!["code"]);

    private static string Problem(JsonElement problem) => problem.GetProperty("code").GetString()!;

    [Fact]
    public async Task Sign_up_sends_the_verification_email_and_the_link_verifies_once()
    {
        using var client = factory.CreateClient();
        var (email, id, _, _) = await RegisterAsync(client, verify: false);
        Assert.Equal("False", await ScalarAsync("select email_confirmed from app.users where id = @id", ("id", id)));
        var mail = factory.LastEmail(email, "email-verification");
        Assert.NotNull(mail);
        Assert.Matches("^[0-9]{6}$", mail.Data!["code"]);
        Assert.Contains(mail.Data["token"], mail.Data["link"], StringComparison.Ordinal);
        Assert.Contains("/auth/verify-email?token=", mail.Data["link"], StringComparison.Ordinal);

        // only hashes are stored
        Assert.DoesNotContain(mail.Data["token"], await ScalarAsync("select encode(token_hash, 'hex') from app.user_action_tokens where user_id = @id", ("id", id)), StringComparison.Ordinal);

        var ok = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { token = mail.Data["token"], clientType = "mobile" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var okBody = await ok.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(okBody.GetProperty("emailVerified").GetBoolean());
        Assert.False(okBody.TryGetProperty("accessToken", out _));   // p8 M7: the link never signs in
        var login = await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.True((await GetMeAsync(client, (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!)).GetProperty("emailVerified").GetBoolean());

        var again = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { token = mail.Data["token"] });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
        Assert.Equal("invalid_or_expired_code", Problem(await again.Content.ReadFromJsonAsync<JsonElement>()));
        Assert.Equal("1", await ScalarAsync("select count(*) from app.security_events where user_id = @id and event_type = 'EMAIL_VERIFIED'", ("id", id)));
    }

    [Fact]
    public async Task The_six_digit_code_verifies_and_five_wrong_codes_burn_the_token()
    {
        using var client = factory.CreateClient();
        var (email, _, _, _) = await RegisterAsync(client, verify: false);
        var (email2, _, _, _) = await RegisterAsync(client, verify: false);
        var good = await CodeOfAsync(factory, email);
        var wrong = good == "000000" ? "111111" : "000000";

        var ok = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email, code = good });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.False((await ok.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("accessToken", out _));   // no clientType: no sign-in

        var good2 = await CodeOfAsync(factory, email2);
        for (var i = 0; i < 2; i++)   // p11 CR-3: 3 tries; the 3rd wrong one answers 400 otp_attempts_exceeded
        {
            var bad = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = email2, code = wrong });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        }

        var third = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = email2, code = wrong });
        Assert.Equal(HttpStatusCode.BadRequest, third.StatusCode);
        Assert.Equal("otp_attempts_exceeded", Problem(await third.Content.ReadFromJsonAsync<JsonElement>()));
        var late = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = email2, code = good2 });
        Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
        Assert.Equal("otp_attempts_exceeded", Problem(await late.Content.ReadFromJsonAsync<JsonElement>()));

        var unknown = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = NewEmail(), code = "123456" });
        Assert.Equal("invalid_or_expired_code", Problem(await unknown.Content.ReadFromJsonAsync<JsonElement>()));
    }

    [Fact]
    public async Task Resend_is_always_202_throttled_and_replaces_the_old_token()
    {
        using var client = factory.CreateClient();
        var (email, id, _, _) = await RegisterAsync(client, verify: false);
        var first = factory.LastEmail(email, "email-verification")!;
        var before = factory.Emails.Count;

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/verify-email/resend", new { email = NewEmail() })).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/verify-email/resend", new { email })).StatusCode);
        Assert.Equal(before, factory.Emails.Count);   // unknown address and the 60 s gap: nothing sent

        await AgeTokensAsync(id);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/verify-email/resend", new { email })).StatusCode);
        var second = factory.LastEmail(email, "email-verification")!;
        Assert.NotEqual(first.Data!["token"], second.Data!["token"]);

        var old = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { token = first.Data["token"] });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, old.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { token = second.Data["token"] })).StatusCode);
    }

    [Fact]
    public async Task Submit_guard_needs_a_verified_email()
    {
        using var client = factory.CreateClient();
        var (email, id, _, _) = await RegisterAsync(client, verify: false);
        using var scope = factory.Services.CreateScope();
        var guard = scope.ServiceProvider.GetRequiredService<IProjectSubmitGuard>();
        Assert.False(await guard.CanSubmitAsync(id, CancellationToken.None));

        await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email, code = await CodeOfAsync(factory, email) });
        Assert.True(await guard.CanSubmitAsync(id, CancellationToken.None));
    }

    [Fact]
    public async Task Forgot_password_does_not_reveal_accounts_and_reset_ends_all_sessions()
    {
        using var client = factory.CreateClient();
        var (email, id, tokens, _) = await RegisterAsync(client);
        var refresh = tokens.GetProperty("refreshToken").GetString()!;
        var before = factory.Emails.Count;

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/password/forgot", new { email = NewEmail() })).StatusCode);
        Assert.Equal(before, factory.Emails.Count);

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/password/forgot", new { email })).StatusCode);
        var mail = factory.LastEmail(email, "password-reset")!;
        var token = mail.Data!["token"];
        Assert.Contains("/auth/reset-password?token=", mail.Data["link"], StringComparison.Ordinal);

        var weak = await client.PostAsJsonAsync("/api/v1/auth/password/reset", new { token, newPassword = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var bogus = await client.PostAsJsonAsync("/api/v1/auth/password/reset", new { token = "nope", newPassword = "New-Passw0rd" });
        Assert.Equal("invalid_or_expired_token", Problem(await bogus.Content.ReadFromJsonAsync<JsonElement>()));

        var reset = await client.PostAsJsonAsync("/api/v1/auth/password/reset", new { token, newPassword = "New-Passw0rd" });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsJsonAsync("/api/v1/auth/password/reset", new { token, newPassword = "Other-Passw0rd" })).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = "New-Passw0rd" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh })).StatusCode);
        Assert.Equal("1", await ScalarAsync("select count(*) from app.security_events where user_id = @id and event_type = 'PASSWORD_RESET_COMPLETED'", ("id", id)));
    }

    [Fact]
    public async Task Web_clients_get_the_refresh_token_only_in_an_http_only_cookie()
    {
        using var client = factory.CreateClient();
        var (email, _, tokens, response) = await RegisterAsync(client, clientType: "web");

        Assert.False(tokens.TryGetProperty("refreshToken", out _));
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("rt=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/v1/auth", cookie, StringComparison.OrdinalIgnoreCase);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = Password, clientType = "web" });
        var cookieValue = CookieValue(login);
        Assert.False((await login.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("refreshToken", out _));

        var refreshed = await PostWithCookieAsync(client, "/api/v1/auth/refresh", cookieValue);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var rotated = CookieValue(refreshed);
        Assert.NotEqual(cookieValue, rotated);
        Assert.True((await refreshed.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("accessToken", out _));

        // reuse of the old cookie value after the UAT-14 grace window = theft: 401, and the family (including the new token) is revoked
        await using (var connection = await OpenAsync())
        {
            await using var backdate = new NpgsqlCommand(
                "update app.refresh_tokens set revoked_at = revoked_at - interval '120 seconds' where token_hash = @h", connection);
            backdate.Parameters.AddWithValue("h", Platform.Modules.Identity.Application.JwtTokenService.HashRefreshToken(cookieValue));
            Assert.Equal(1, await backdate.ExecuteNonQueryAsync());
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostWithCookieAsync(client, "/api/v1/auth/refresh", cookieValue)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostWithCookieAsync(client, "/api/v1/auth/refresh", rotated)).StatusCode);

        var logout = await PostWithCookieAsync(client, "/api/v1/auth/logout", rotated);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Contains(logout.Headers.GetValues("Set-Cookie"), c => c.StartsWith("rt=;", StringComparison.Ordinal) || c.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Mobile_clients_get_the_refresh_token_in_the_body_and_no_cookie()
    {
        using var client = factory.CreateClient();
        var (_, _, tokens, response) = await RegisterAsync(client, clientType: "mobile");

        Assert.False(string.IsNullOrEmpty(tokens.GetProperty("refreshToken").GetString()));
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Marketing_opt_in_is_stored_as_a_consent_row_only_when_ticked()
    {
        using var client = factory.CreateClient();
        var (_, yes, _, _) = await RegisterAsync(client, marketing: true, verify: false);
        var (_, no, _, _) = await RegisterAsync(client, marketing: false, verify: false);

        Assert.Equal("1", await ScalarAsync("select count(*) from app.consents where user_id = @id and document_type = 'MARKETING'", ("id", yes)));
        Assert.Equal("0", await ScalarAsync("select count(*) from app.consents where user_id = @id and document_type = 'MARKETING'", ("id", no)));
        Assert.Equal("2", await ScalarAsync("select count(*) from app.consents where user_id = @id and document_type in ('TERMS','PRIVACY')", ("id", no)));
    }

    [Fact]
    public async Task P8M7_an_unverified_sign_up_cannot_sign_in_until_the_code_is_verified()
    {
        using var client = factory.CreateClient();
        var (email, id, _, _) = await RegisterAsync(client, verify: false);

        // wrong password: the usual 401, nothing about the verification state
        var wrong = await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = "Wrong-Passw0rd" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        var blocked = await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = Password });
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        var problem = await blocked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("email_not_verified", Problem(problem));
        Assert.False(problem.TryGetProperty("accessToken", out _));
        Assert.Equal("1", await ScalarAsync("select count(*) from app.security_events where user_id = @id and event_type = 'SIGN_IN_FAILED' and failure_reason = 'email_not_verified'", ("id", id)));
        Assert.Equal("0", await ScalarAsync("select count(*) from app.refresh_tokens where user_id = @id", ("id", id)));

        // the code with a client type verifies and signs in (web: refresh token in the cookie)
        var verified = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email, code = await CodeOfAsync(factory, email), clientType = "web" });
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        var tokens = await verified.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(tokens.TryGetProperty("refreshToken", out _));
        Assert.Contains(verified.Headers.GetValues("Set-Cookie"), c => c.StartsWith("rt=", StringComparison.Ordinal));
        Assert.True((await GetMeAsync(client, tokens.GetProperty("accessToken").GetString()!)).GetProperty("emailVerified").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = Password })).StatusCode);
    }

    [Fact]
    public async Task P8M7_an_unverified_session_from_before_the_rule_stops_at_refresh()
    {
        using var client = factory.CreateClient();
        var (_, id, tokens, _) = await RegisterAsync(client);   // verified, has a mobile refresh token
        await ScalarAsync("update app.users set email_confirmed = false where id = @id", ("id", id));

        var refresh = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = tokens.GetProperty("refreshToken").GetString() });
        Assert.Equal(HttpStatusCode.Forbidden, refresh.StatusCode);
        Assert.Equal("email_not_verified", Problem(await refresh.Content.ReadFromJsonAsync<JsonElement>()));
    }

    [Fact]
    public async Task P8M7_the_email_of_an_unverified_sign_up_can_be_changed_with_the_password()
    {
        using var client = factory.CreateClient();
        var (email, id, _, _) = await RegisterAsync(client, verify: false);
        var (taken, _, _, _) = await RegisterAsync(client, verify: false);
        var oldCode = await CodeOfAsync(factory, email);
        var newEmail = NewEmail();
        const string Path = "/api/v1/auth/verify-email/change-email";

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Path, new { email, password = "Wrong-Passw0rd", newEmail })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Path, new { email, password = Password, newEmail = "not-an-email" })).StatusCode);
        var dup = await client.PostAsJsonAsync(Path, new { email, password = Password, newEmail = taken });
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);
        Assert.Equal("email_already_registered", Problem(await dup.Content.ReadFromJsonAsync<JsonElement>()));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync(Path, new { email, password = Password, newEmail })).StatusCode);   // within 60 s of the sign-up code

        await AgeTokensAsync(id);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(Path, new { email, password = Password, newEmail })).StatusCode);
        Assert.Equal(newEmail.ToUpperInvariant(), await ScalarAsync("select normalized_email from app.users where id = @id", ("id", id)));
        Assert.Equal("1", await ScalarAsync("select count(*) from app.security_events where user_id = @id and event_type = 'EMAIL_VERIFICATION_REQUESTED' and failure_reason = 'email_changed'", ("id", id)));

        // the old code is dead, the new one (sent to the new address) verifies and signs in
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = newEmail, code = oldCode })).StatusCode);
        var verified = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = newEmail, code = await CodeOfAsync(factory, newEmail), clientType = "mobile" });
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.True((await verified.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("accessToken", out _));

        var already = await client.PostAsJsonAsync(Path, new { email = newEmail, password = Password, newEmail = NewEmail() });
        Assert.Equal(HttpStatusCode.Conflict, already.StatusCode);
        Assert.Equal("email_already_verified", Problem(await already.Content.ReadFromJsonAsync<JsonElement>()));
    }

    [Fact]
    public async Task P8M7_sign_ups_unverified_for_7_days_are_closed_and_audited()
    {
        using var client = factory.CreateClient();
        var (_, old, _, _) = await RegisterAsync(client, verify: false);
        var (_, recent, _, _) = await RegisterAsync(client, verify: false);
        var (_, verified, _, _) = await RegisterAsync(client);
        await ScalarAsync("update app.users set created_at = now() - interval '8 days' where id = any(@ids)", ("ids", new[] { old, verified }));
        await ScalarAsync("update app.users set created_at = now() - interval '6 days' where id = @id", ("id", recent));

        for (var i = 0; i < 50; i++)
        {
            using var scope = factory.Services.CreateScope();
            var cleaner = ActivatorUtilities.CreateInstance<Platform.Modules.Identity.Application.UnverifiedAccountCleaner>(scope.ServiceProvider);
            if (await cleaner.RunAsync(CancellationToken.None) == 0 || await ScalarAsync("select status from app.users where id = @id", ("id", old)) == "DELETED")
            {
                break;
            }
        }

        Assert.Equal("DELETED|||true", await ScalarAsync("select status || '|' || coalesce(email, '') || '|' || coalesce(password_hash, '') || '|' || (anonymized_at is not null) from app.users where id = @id", ("id", old)));
        Assert.Equal("1", await ScalarAsync("select count(*) from app.security_events where user_id = @id and event_type = 'ACCOUNT_DELETED' and failure_reason = 'unverified_expired' and method is null", ("id", old)));
        Assert.Equal("ACTIVE", await ScalarAsync("select status from app.users where id = @id", ("id", recent)));
        Assert.Equal("ACTIVE", await ScalarAsync("select status from app.users where id = @id", ("id", verified)));
    }

    [Fact]
    public async Task Auth_endpoints_are_rate_limited_per_ip_and_per_identifier_with_a_429_problem()
    {
        using var limited = factory.WithWebHostBuilder(b => b
            .UseSetting("RateLimiting:AuthPerIpPerWindow", "8")
            .UseSetting("RateLimiting:AuthPerIdentifierPerWindow", "3"));
        using var client = limited.CreateClient();

        // identifier limit: 3 per minute per email, then 429
        var email = NewEmail();
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = "x" })).StatusCode);
        }

        var blocked = await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = "x" });
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal("application/problem+json", blocked.Content.Headers.ContentType?.MediaType);
        Assert.True(blocked.Headers.Contains("Retry-After"));
        var problem = await blocked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("rate_limited", Problem(problem));
        Assert.True(problem.TryGetProperty("traceId", out _));

        // another identifier is still served until the IP limit (8 requests in total, 4 used) is reached
        for (var i = 0; i < 4; i++)
        {
            await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email = NewEmail(), password = "x" });
        }

        var ipBlocked = await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email = NewEmail(), password = "x" });
        Assert.Equal(HttpStatusCode.TooManyRequests, ipBlocked.StatusCode);

        // endpoints outside /auth are never limited
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }

    private static string CookieValue(HttpResponseMessage response)
    {
        var header = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("rt=", StringComparison.Ordinal));
        return header["rt=".Length..header.IndexOf(';', StringComparison.Ordinal)];
    }

    private static async Task<HttpResponseMessage> PostWithCookieAsync(HttpClient client, string path, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { }) };
        request.Headers.Add("Cookie", "rt=" + cookie);
        return await client.SendAsync(request);
    }
}
