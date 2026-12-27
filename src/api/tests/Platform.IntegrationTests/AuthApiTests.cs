using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Domain;
using Platform.SharedKernel;

namespace Platform.IntegrationTests;

/// <summary>
/// Auth end to end through the real pipeline on dsr_dev. Each test registers its own users; <see cref="DisposeAsync"/>
/// deletes every row they created (history rows included, with the append-only trigger disabled inside one
/// transaction of the owner role: test clean-up only).
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class AuthApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Password = "Passw0rd-Test";
    private readonly List<Guid> _userIds = [];
    private readonly DateTimeOffset _started = DateTimeOffset.UtcNow.AddSeconds(-5);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var connection = await OpenAsync("Migrator");
        var target = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        if (target.Host is not ("localhost" or "127.0.0.1" or "::1")
            || !(target.Database!.EndsWith("_dev", StringComparison.Ordinal) || target.Database.EndsWith("_test", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Refusing test clean-up: it disables a protection trigger and only runs on localhost *_dev / *_test databases.");
        }

        await using var tx = await connection.BeginTransactionAsync();
        const string sql = """
            alter table app.security_events disable trigger trg_security_events_append_only;
            delete from app.security_events where user_id = any(@ids) or (user_id is null and occurred_at >= @since);
            alter table app.security_events enable trigger trg_security_events_append_only;
            delete from app.otp_requests where user_id = any(@ids);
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

    private async Task<NpgsqlConnection> OpenAsync(string name)
    {
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var connection = new NpgsqlConnection(configuration.GetConnectionString(name));
        await connection.OpenAsync();
        return connection;
    }

    private static object RegisterBody(string email, bool terms = true) => new
    {
        fullName = "Test Client",
        email,
        password = Password,
        preferredLanguage = "EN",
        acceptTerms = terms,
        acceptPrivacy = true,
        termsVersion = "2026-12",
        privacyVersion = "2026-12",
        marketingOptIn = false,
    };

    private static string NewEmail() => $"it-{Guid.NewGuid():N}@test.local";

    private async Task<(string Email, JsonElement Tokens)> RegisterAsync(HttpClient client)
    {
        var email = NewEmail();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register/email", RegisterBody(email));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        Assert.False((await response.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("accessToken", out _));   // p8 M7: no tokens before the code

        // p8 M7: the emailed 6-digit code verifies the email and signs the client in
        var code = factory.LastEmail(email, "email-verification")!.Data!["code"];
        var verified = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { email, code, clientType = "mobile" });
        Assert.True(verified.StatusCode == HttpStatusCode.OK, await verified.Content.ReadAsStringAsync());
        var tokens = await verified.Content.ReadFromJsonAsync<JsonElement>();
        var me = await GetMeAsync(client, tokens.GetProperty("accessToken").GetString()!);
        _userIds.Add(me.GetProperty("id").GetGuid());
        return (email, tokens);
    }

    private static async Task<JsonElement> GetMeAsync(HttpClient client, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string? accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await client.SendAsync(request);
    }

    private async Task<string> CreateAdminAndSignInAsync(HttpClient client)
    {
        var email = NewEmail();
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var hash = new PasswordHasher<AppUser>().HashPassword(new AppUser(), Password);
        await using var connection = await OpenAsync("Migrator");
        await using var command = new NpgsqlCommand(
            "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, password_hash, security_stamp) values (@id, @id::text, @id::text, 'Test Admin', @e, @ne, @h, 'x'); " +
            "insert into app.role_grants (id, user_id, role) values (@gid, @id, 'ADMIN')", connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("e", email);
        command.Parameters.AddWithValue("ne", email.ToUpperInvariant());
        command.Parameters.AddWithValue("h", hash);
        command.Parameters.AddWithValue("gid", Guid.CreateVersion7());
        await command.ExecuteNonQueryAsync();

        var login = await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();

        // FR-08: the password step returns a challenge; the emailed code finishes the sign-in with amr = [pwd, mfa].
        Assert.True(body.GetProperty("mfaRequired").GetBoolean());
        Assert.False(body.TryGetProperty("accessToken", out _));
        var code = factory.LastEmail(email, "admin-mfa")!.Data!["code"];
        var verify = await client.PostAsJsonAsync("/api/v1/auth/mfa/verify", new { mfaToken = body.GetProperty("mfaToken").GetString(), code });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        return (await verify.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    [Fact]
    public async Task Parallel_sign_ins_of_one_account_all_succeed()   // PERF-01: used to give 500 (xmin concurrency on the user row)
    {
        using var client = factory.CreateClient();
        var (email, _) = await RegisterAsync(client);

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ =>
            client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = Password })));

        foreach (var r in responses)
        {
            Assert.True(r.StatusCode == HttpStatusCode.OK, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        }
    }

    [Fact]
    public async Task Register_then_sign_in_returns_200_and_me_shows_the_client_role()
    {
        using var client = factory.CreateClient();
        var (email, _) = await RegisterAsync(client);

        var login = await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var tokens = await login.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(900, tokens.GetProperty("expiresIn").GetInt32());
        var me = await GetMeAsync(client, tokens.GetProperty("accessToken").GetString()!);
        Assert.Equal(email, me.GetProperty("email").GetString());
        Assert.Equal("Client", Assert.Single(me.GetProperty("roles").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task Register_without_accepting_terms_is_400_validation_failed()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/register/email", RegisterBody(NewEmail(), terms: false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("validation_failed", problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("acceptTerms", out _));
    }

    [Fact]
    public async Task Registering_a_client_email_twice_is_409_email_already_registered()
    {
        using var client = factory.CreateClient();
        var (email, _) = await RegisterAsync(client);

        var response = await client.PostAsJsonAsync("/api/v1/auth/register/email", RegisterBody(email));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("email_already_registered", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Registering_the_same_email_in_another_case_is_409()
    {
        // P3M1-2: the unique index works on the upper-cased email, so A@x.com and a@X.com are the same address
        using var client = factory.CreateClient();
        var (email, _) = await RegisterAsync(client);
        var local = email.Split('@')[0];
        var domain = email.Split('@')[1];
        var swapped = local.ToUpperInvariant() + "@" + domain.ToLowerInvariant();
        Assert.NotEqual(email, swapped);

        var response = await client.PostAsJsonAsync("/api/v1/auth/register/email", RegisterBody(swapped));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("email_already_registered", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Registering_with_an_admin_email_is_the_same_409_as_any_other_email()
    {
        using var client = factory.CreateClient();
        await CreateAdminAndSignInAsync(client);
        var adminEmail = await LastAdminEmailAsync();

        var response = await client.PostAsJsonAsync("/api/v1/auth/register/email", RegisterBody(adminEmail));

        // P3M6-15: identical status, code and text to a client email, so sign-up never reveals a staff account
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("email_already_registered", body.GetProperty("code").GetString());
        using var other = factory.CreateClient();
        var (clientEmail, _) = await RegisterAsync(other);
        var clientResponse = await other.PostAsJsonAsync("/api/v1/auth/register/email", RegisterBody(clientEmail));
        Assert.Equal(response.StatusCode, clientResponse.StatusCode);
        var clientBody = await clientResponse.Content.ReadFromJsonAsync<JsonElement>();
        static string[] Fixed(JsonElement e) => [.. e.EnumerateObject()
            .Where(p => p.Value.ValueKind == JsonValueKind.String && p.Name is not ("traceId" or "instance"))
            .Select(p => p.Name + "=" + p.Value.GetString()).Order()];
        Assert.Equal(Fixed(clientBody), Fixed(body));   // same body, field by field
    }

    private async Task<string> LastAdminEmailAsync()
    {
        await using var connection = await OpenAsync("Migrator");
        await using var command = new NpgsqlCommand("select email from app.users where id = @id", connection);
        command.Parameters.AddWithValue("id", _userIds[^1]);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    public async Task Wrong_password_is_401_unauthenticated_problem_json()
    {
        using var client = factory.CreateClient();
        var (email, _) = await RegisterAsync(client);

        var response = await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = "Wrong-Passw0rd" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("unauthenticated", problem.GetProperty("code").GetString());
        Assert.Equal(401, problem.GetProperty("status").GetInt32());
        Assert.True(problem.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        using var client = factory.CreateClient();
        var (email, _) = await RegisterAsync(client);

        for (var i = 0; i < 5; i++)
        {
            await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = "Wrong-Passw0rd" });
        }

        var response = await client.PostAsJsonAsync("/api/v1/auth/login/email", new { email, password = Password });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Missing_or_invalid_token_is_401_and_unknown_route_is_404_problem()
    {
        using var client = factory.CreateClient();

        var noToken = await GetAsync(client, "/api/v1/me", null);
        var badToken = await GetAsync(client, "/api/v1/me", "not-a-jwt");
        var (_, tokens) = await RegisterAsync(client);
        var unknown = await GetAsync(client, "/api/v1/does-not-exist", tokens.GetProperty("accessToken").GetString());

        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);
        Assert.Equal("unauthenticated", (await noToken.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, badToken.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("not_found", (await unknown.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Client_gets_403_on_admin_clients_and_admin_gets_200()
    {
        using var client = factory.CreateClient();
        var (_, clientTokens) = await RegisterAsync(client);
        var adminToken = await CreateAdminAndSignInAsync(client);

        var forbidden = await GetAsync(client, "/api/v1/admin/clients", clientTokens.GetProperty("accessToken").GetString());
        var allowed = await GetAsync(client, "/api/v1/admin/clients?page=1&pageSize=5", adminToken);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var problem = await forbidden.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("forbidden", problem.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var page = await allowed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(5, page.GetProperty("pageSize").GetInt32());
        Assert.True(page.GetProperty("total").GetInt32() >= 1);
        Assert.NotEmpty(page.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_reuse_revokes_the_family()
    {
        using var client = factory.CreateClient();
        var (_, first) = await RegisterAsync(client);
        var refresh1 = first.GetProperty("refreshToken").GetString()!;

        var rotated = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh1 });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var second = await rotated.Content.ReadFromJsonAsync<JsonElement>();
        var refresh2 = second.GetProperty("refreshToken").GetString()!;
        Assert.NotEqual(refresh1, refresh2);

        // Reuse after the grace window (UAT-14) = theft: 401 and the whole family is revoked.
        await BackdateRotationAsync(refresh1, seconds: 120);
        var reuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh1 });
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);

        var afterReuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh2 });
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task UAT14_a_just_rotated_token_used_again_within_the_grace_window_keeps_the_session()
    {
        using var client = factory.CreateClient();
        var (_, first) = await RegisterAsync(client);
        var refresh1 = first.GetProperty("refreshToken").GetString()!;

        var rotated = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh1 });
        var refresh2 = (await rotated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refreshToken").GetString()!;

        // A reload aborted the answer that carried refresh2, so the browser sends refresh1 again a moment later.
        var again = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh1 });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var refresh3 = (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refreshToken").GetString()!;
        Assert.NotEqual(refresh2, refresh3);

        // Both successors still work: the family was not revoked.
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh3 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh2 })).StatusCode);
    }

    [Fact]
    public async Task UAT14_concurrent_refreshes_with_the_same_token_all_succeed()
    {
        using var client = factory.CreateClient();
        var (_, first) = await RegisterAsync(client);
        var refresh1 = first.GetProperty("refreshToken").GetString()!;

        var answers = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh1 })));
        Assert.All(answers, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));

        foreach (var a in answers)
        {
            var next = (await a.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refreshToken").GetString()!;
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = next })).StatusCode);
        }
    }

    [Fact]
    public async Task UAT14_no_grace_after_logout()
    {
        using var client = factory.CreateClient();
        var (_, first) = await RegisterAsync(client);
        var refresh1 = first.GetProperty("refreshToken").GetString()!;
        var rotated = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh1 });
        var refresh2 = (await rotated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refreshToken").GetString()!;
        await client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = refresh2 });

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh1 })).StatusCode);
    }

    /// <summary>Moves the rotation of a refresh token into the past (outside the UAT-14 grace window).</summary>
    private async Task BackdateRotationAsync(string rawToken, int seconds)
    {
        await using var connection = await OpenAsync("Migrator");
        await using var command = new NpgsqlCommand(
            "update app.refresh_tokens set revoked_at = revoked_at - make_interval(secs => @s) where token_hash = @h", connection);
        command.Parameters.AddWithValue("s", (double)seconds);
        command.Parameters.AddWithValue("h", Platform.Modules.Identity.Application.JwtTokenService.HashRefreshToken(rawToken));
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        using var client = factory.CreateClient();
        var (_, tokens) = await RegisterAsync(client);
        var refresh = tokens.GetProperty("refreshToken").GetString()!;

        var logout = await client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = refresh });
        var after = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh });

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Access_policy_hides_unknown_projects_from_every_role()
    {
        using var scope = factory.Services.CreateScope();
        var policy = scope.ServiceProvider.GetRequiredService<IAccessPolicy>();
        var unknown = Guid.NewGuid();

        foreach (var role in new[] { Roles.Client, Roles.Freelancer, Roles.Admin })
        {
            var user = new CurrentUser(Guid.NewGuid(), [role]);
            Assert.False(await policy.CanViewProjectAsync(user, unknown, CancellationToken.None));
            Assert.False(await policy.CanActOnServiceAsync(user, unknown, CancellationToken.None));
        }
    }
}
