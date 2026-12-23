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

    private async Task<(string Email, Guid Id, JsonElement Tokens, HttpResponseMessage Response)> RegisterAsync(HttpClient client, string? clientType = null, bool marketing = false)
    {
        var email = NewEmail();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register/email", Body(email, clientType, marketing));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var tokens = await response.Content.ReadFromJsonAsync<JsonElement>();
        var me = await GetMeAsync(client, tokens.GetProperty("accessToken").GetString()!);
        var id = me.GetProperty("id").GetGuid();
        _userIds.Add(id);
        return (email, id, tokens, response);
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
        var (email, id, tokens, _) = await RegisterAsync(client);
        var me = await GetMeAsync(client, tokens.GetProperty("accessToken").GetString()!);
        Assert.False(me.GetProperty("emailVerified").GetBoolean());
        var mail = factory.LastEmail(email, "email-verification");
        Assert.NotNull(mail);
        Assert.Matches("^[0-9]{6}$", mail.Data!["code"]);
        Assert.Contains(mail.Data["token"], mail.Data["link"], StringComparison.Ordinal);
        Assert.Contains("/auth/verify-email?token=", mail.Data["link"], StringComparison.Ordinal);

        // only hashes are stored
        Assert.DoesNotContain(mail.Data["token"], await ScalarAsync("select encode(token_hash, 'hex') from app.user_action_tokens where user_id = @id", ("id", id)), StringComparison.Ordinal);

        var ok = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { token = mail.Data["token"] });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.True((await GetMeAsync(client, tokens.GetProperty("accessToken").GetString()!)).GetProperty("emailVerified").GetBoolean());

        var again = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { token = mail.Data["token"] });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
        Assert.Equal("invalid_or_expired_code", Problem(await again.Content.ReadFromJsonAsync<JsonElement>()));
        Assert.Equal("1", await ScalarAsync("select count(*) from app.security_events where user_id = @id and event_type = 'EMAIL_VERIFIED'", ("id", id)));
    }

    [Fact]
    public async Task The_six_digit_code_verifies_and_five_wrong_codes_burn_the_token()
    {
        using var client = factory.CreateClient();
        var (email, _, _, _) = await RegisterAsync(client);
        var (email2, _, _, _) = await RegisterAsync(client);
        var good = await CodeOfAsync(factory, email);
        var wrong = good == "000000" ? "111111" : "000000";

        var ok = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email, code = good });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        var good2 = await CodeOfAsync(factory, email2);
        for (var i = 0; i < 5; i++)
        {
            var bad = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = email2, code = wrong });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        }

        var late = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = email2, code = good2 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, late.StatusCode);

        var unknown = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email = NewEmail(), code = "123456" });
        Assert.Equal("invalid_or_expired_code", Problem(await unknown.Content.ReadFromJsonAsync<JsonElement>()));
    }

    [Fact]
    public async Task Resend_is_always_202_throttled_and_replaces_the_old_token()
    {
        using var client = factory.CreateClient();
        var (email, id, _, _) = await RegisterAsync(client);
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
        var (email, id, _, _) = await RegisterAsync(client);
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

        // reuse of the old cookie value = theft: 401, and the family (including the new token) is revoked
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
        var (_, yes, _, _) = await RegisterAsync(client, marketing: true);
        var (_, no, _, _) = await RegisterAsync(client, marketing: false);

        Assert.Equal("1", await ScalarAsync("select count(*) from app.consents where user_id = @id and document_type = 'MARKETING'", ("id", yes)));
        Assert.Equal("0", await ScalarAsync("select count(*) from app.consents where user_id = @id and document_type = 'MARKETING'", ("id", no)));
        Assert.Equal("2", await ScalarAsync("select count(*) from app.consents where user_id = @id and document_type in ('TERMS','PRIVACY')", ("id", no)));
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
