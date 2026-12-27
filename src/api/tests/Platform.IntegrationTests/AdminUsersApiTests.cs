using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Application;
using Platform.Modules.Identity.Domain;
using Platform.SharedKernel;

namespace Platform.IntegrationTests;

/// <summary>
/// B1 M2 t2: admin user management (FR-12..FR-17, BR-22) and FR-16 on every sign-in path, against dsr_dev. Everything is
/// named qa-p3m2-*; <see cref="DisposeAsync"/> removes the users and all rows hanging on them (append-only rows included;
/// localhost *_dev / *_test only).
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class AdminUsersApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Admin = "/api/v1/admin/";
    private const string Auth = "/api/v1/auth/";
    private const string Password = "Passw0rd-Test";
    private readonly List<Guid> _userIds = [];
    private readonly List<string> _mobiles = [];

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
            create temp table qa_ids on commit drop as
                select id from app.users where email like 'qa-p3m2-%@test.local' or id = any(@ids);
            alter table app.audit_log disable trigger trg_audit_log_append_only;
            delete from app.audit_log where actor_user_id in (select id from qa_ids) or entity_id in (select id from qa_ids);
            alter table app.audit_log enable trigger trg_audit_log_append_only;
            alter table app.security_events disable trigger trg_security_events_append_only;
            delete from app.security_events where user_id in (select id from qa_ids);
            alter table app.security_events enable trigger trg_security_events_append_only;
            delete from app.service_assignments where freelancer_id in (select id from qa_ids);
            delete from app.project_services where project_id in (select id from app.projects where client_id in (select id from qa_ids));
            delete from app.projects where client_id in (select id from qa_ids);
            delete from app.freelancer_services where freelancer_id in (select id from qa_ids);
            delete from app.freelancer_cities where freelancer_id in (select id from qa_ids);
            delete from app.freelancer_work_roles where freelancer_id in (select id from qa_ids);
            delete from app.freelancer_profiles where user_id in (select id from qa_ids);
            delete from app.otp_requests where user_id in (select id from qa_ids) or destination = any(@mobiles);
            delete from app.refresh_tokens where user_id in (select id from qa_ids);
            delete from app.user_action_tokens where user_id in (select id from qa_ids) or created_by in (select id from qa_ids);
            alter table app.consents disable trigger trg_consents_append_only;
            delete from app.consents where user_id in (select id from qa_ids);
            alter table app.consents enable trigger trg_consents_append_only;
            delete from app.external_logins where user_id in (select id from qa_ids);
            delete from app.role_grants where user_id in (select id from qa_ids) or granted_by in (select id from qa_ids);
            update app.users set status_changed_by = null where status_changed_by in (select id from qa_ids);
            delete from app.users where id in (select id from qa_ids);
            """;
        await using var command = new NpgsqlCommand(sql, connection, tx);
        command.Parameters.AddWithValue("ids", _userIds.ToArray());
        command.Parameters.AddWithValue("mobiles", _mobiles.ToArray());
        await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    // ---------------------------------------------------------------- helpers

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("Migrator"));
        await connection.OpenAsync();
        return connection;
    }

    private static string NewEmail() => $"qa-p3m2-{Guid.NewGuid():N}@test.local";

    private string NewMobile()
    {
        var number = "+9665" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
        _mobiles.Add(number);
        return number;
    }

    private async Task<Guid> CreateUserAsync(string role, string? email = null, string? mobile = null, string? password = Password)
    {
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        email ??= NewEmail();
        var hash = password is null ? null : new PasswordHasher<AppUser>().HashPassword(new AppUser(), password);
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, mobile_e164, password_hash, security_stamp, preferred_language) " +
            "values (@id, @id::text, @id::text, 'qa-p3m2 user', @e, @ne, true, @m, @h, 'x', 'EN'); " +
            "insert into app.role_grants (id, user_id, role) values (@gid, @id, @role)", connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("e", email);
        command.Parameters.AddWithValue("ne", email.ToUpperInvariant());
        command.Parameters.AddWithValue("m", (object?)mobile ?? DBNull.Value);
        command.Parameters.AddWithValue("h", (object?)hash ?? DBNull.Value);
        command.Parameters.AddWithValue("gid", Guid.CreateVersion7());
        command.Parameters.AddWithValue("role", role);
        await command.ExecuteNonQueryAsync();
        return id;
    }

    private HttpClient ClientWith(string? token)
    {
        var client = factory.CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    private string Token(Guid userId, string role, params string[] amr)
        => factory.Services.GetRequiredService<JwtTokenService>().CreateAccessToken(userId, [role], "EN", amr);

    private async Task<(HttpClient Client, Guid Id)> AdminClientAsync()
    {
        var id = await CreateUserAsync("ADMIN");
        return (ClientWith(Token(id, Roles.Admin, "pwd", "mfa")), id);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string> ErrorCode(HttpResponseMessage response) => (await JsonOf(response)).GetProperty("code").GetString()!;

    /// <summary>Active catalog services of one type (first N) and the first cities, read straight from the seed.</summary>
    private async Task<Guid[]> CatalogIdsAsync(string type, int count)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand("select id from app.catalog_services where is_active and service_type = @t order by display_order, code limit @n", connection);
        command.Parameters.AddWithValue("t", type);
        command.Parameters.AddWithValue("n", count);
        var ids = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) { ids.Add(reader.GetGuid(0)); }
        return [.. ids];
    }

    private async Task<Guid[]> CityIdsAsync(int count)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand("select id from app.cities where is_active order by display_order, code limit @n", connection);
        command.Parameters.AddWithValue("n", count);
        var ids = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) { ids.Add(reader.GetGuid(0)); }
        return [.. ids];
    }

    private async Task<object> FreelancerBodyAsync(string? email = null, string? mobile = null, string[]? roles = null, string language = "EN", string? name = null)
    {
        var designIds = await CatalogIdsAsync("DESIGN", 1);
        var cities = await CityIdsAsync(1);
        return new
        {
            fullName = name ?? "qa-p3m2 freelancer",
            email = email ?? NewEmail(),
            mobile = mobile ?? NewMobile(),
            preferredLanguage = language,
            bio = "qa-p3m2 bio",
            cityIds = cities,
            workRoles = roles ?? ["Designer"],
            serviceIds = designIds,
        };
    }

    private async Task<JsonElement> CreateFreelancerAsync(HttpClient admin, object? body = null)
    {
        var response = await admin.PostAsJsonAsync(Admin + "freelancers", body ?? await FreelancerBodyAsync());
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var created = await JsonOf(response);
        _userIds.Add(created.GetProperty("id").GetGuid());
        return created;
    }

    private static object AcceptBody(string token) => new { token, password = Password, clientType = "mobile", acceptTerms = true, acceptPrivacy = true, termsVersion = "2026-12", privacyVersion = "2026-12" };

    /// <summary>Creates a freelancer, accepts the invitation and returns the sign-in answer.</summary>
    private async Task<(Guid Id, string Email, string Mobile, JsonElement Tokens)> ActiveFreelancerAsync(HttpClient admin, string[]? roles = null)
    {
        var email = NewEmail();
        var mobile = NewMobile();
        var created = await CreateFreelancerAsync(admin, await FreelancerBodyAsync(email, mobile, roles));
        var token = factory.LastEmail(email, "invitation")!.Data!["token"];
        using var anonymous = ClientWith(null);
        var accepted = await anonymous.PostAsJsonAsync(Auth + "invitations/accept", AcceptBody(token));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        return (created.GetProperty("id").GetGuid(), email, mobile, await JsonOf(accepted));
    }

    private async Task<JsonElement[]> AuditOfAsync(HttpClient admin, Guid entityId)
    {
        var page = await JsonOf(await admin.GetAsync($"{Admin}audit-log?entityId={entityId}"));
        return page.GetProperty("items").EnumerateArray().Reverse().ToArray();
    }

    // ---------------------------------------------------------------- freelancers: create, invitation, accept

    [Fact]
    public async Task A_used_invitation_link_says_already_used_while_unknown_or_replaced_links_stay_invalid_UAT06()
    {
        var (admin, _) = await AdminClientAsync();
        var email = NewEmail();
        var created = await CreateFreelancerAsync(admin, await FreelancerBodyAsync(email));
        var token = factory.LastEmail(email, "invitation")!.Data!["token"];
        using var anonymous = ClientWith(null);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync(Auth + "invitations/accept", AcceptBody(token))).StatusCode);

        var again = await anonymous.PostAsJsonAsync(Auth + "invitations/accept", AcceptBody(token));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("invitation_already_used", await ErrorCode(again));

        var unknown = await anonymous.PostAsJsonAsync(Auth + "invitations/accept", AcceptBody("not-a-real-token-" + Guid.NewGuid().ToString("N")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.StatusCode);
        Assert.Equal("invalid_or_expired_token", await ErrorCode(unknown));
        Assert.NotEqual(Guid.Empty, created.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Creating_a_freelancer_sends_the_invitation_and_accepting_it_activates_the_account()
    {
        var (admin, adminId) = await AdminClientAsync();
        var email = NewEmail();
        var created = await CreateFreelancerAsync(admin, await FreelancerBodyAsync(email, language: "AR"));
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal("INVITED", created.GetProperty("status").GetString());
        Assert.Equal(["Designer"], created.GetProperty("workRoles").EnumerateArray().Select(r => r.GetString()!).ToArray());
        Assert.Single(created.GetProperty("services").EnumerateArray());
        Assert.Single(created.GetProperty("cities").EnumerateArray());

        var mail = factory.LastEmail(email, "invitation")!;
        Assert.Equal("AR", mail.Language);
        Assert.Contains(mail.Data!["token"], mail.Data["link"], StringComparison.Ordinal);
        Assert.Contains("/auth/invitation?token=", mail.Data["link"], StringComparison.Ordinal);   // web route AU-11

        using var anonymous = ClientWith(null);
        var login = await anonymous.PostAsJsonAsync(Auth + "login/email", new { email, password = Password });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);   // no password yet
        var accepted = await anonymous.PostAsJsonAsync(Auth + "invitations/accept", AcceptBody(mail.Data["token"]));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var detail = await JsonOf(await admin.GetAsync($"{Admin}freelancers/{id}"));
        Assert.Equal("ACTIVE", detail.GetProperty("status").GetString());

        var audit = await AuditOfAsync(admin, id);
        var row = Assert.Single(audit, a => a.GetProperty("action").GetString() == "FREELANCER_CREATED");
        Assert.Equal(adminId, row.GetProperty("actorUserId").GetGuid());
        Assert.Equal("FREELANCER_PROFILE", row.GetProperty("entityType").GetString());
        var after = row.GetProperty("after");
        Assert.Equal("***", after.GetProperty("email").GetString());   // personal values are masked
        Assert.Equal("***", after.GetProperty("fullName").GetString());
        Assert.Equal("***", after.GetProperty("mobile").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("before").ValueKind);
    }

    [Fact]
    public async Task Freelancer_validation_conflicts_and_role_rules()
    {
        var (admin, _) = await AdminClientAsync();
        var designIds = await CatalogIdsAsync("DESIGN", 1);
        var implIds = await CatalogIdsAsync("IMPLEMENTATION", 1);
        var cities = await CityIdsAsync(1);
        object Body(string[]? roles, Guid[]? services, string? mobile = null, string? email = null) => new
        {
            fullName = "qa-p3m2 f",
            email = email ?? NewEmail(),
            mobile = mobile ?? NewMobile(),
            workRoles = roles,
            serviceIds = services,
            cityIds = cities,
        };

        // BR-03: at least one work role; invalid fields are 400 with field errors
        var noRole = await admin.PostAsJsonAsync(Admin + "freelancers", Body([], designIds));
        Assert.Equal(HttpStatusCode.BadRequest, noRole.StatusCode);
        Assert.True((await JsonOf(noRole)).GetProperty("errors").TryGetProperty("workRoles", out _));
        var bad = await admin.PostAsJsonAsync(Admin + "freelancers", new { fullName = "", email = "nope", mobile = "123", workRoles = new[] { "Designer" }, cityIds = new[] { Guid.NewGuid() } });
        var errors = (await JsonOf(bad)).GetProperty("errors");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        foreach (var field in new[] { "fullName", "email", "mobile", "cityIds" }) { Assert.True(errors.TryGetProperty(field, out _), field); }

        // P3M6-7: at least one city and one service
        var noCity = await admin.PostAsJsonAsync(Admin + "freelancers", new { fullName = "qa-p3m7 f", email = NewEmail(), mobile = NewMobile(), workRoles = new[] { "Designer" }, serviceIds = designIds, cityIds = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.BadRequest, noCity.StatusCode);
        var noCityBody = await JsonOf(noCity);
        Assert.Equal("validation_failed", noCityBody.GetProperty("code").GetString());
        Assert.Equal("at_least_one", noCityBody.GetProperty("errors").GetProperty("cityIds")[0].GetString());
        var noService = await admin.PostAsJsonAsync(Admin + "freelancers", new { fullName = "qa-p3m7 f", email = NewEmail(), mobile = NewMobile(), workRoles = new[] { "Designer" }, cityIds = cities });
        Assert.Equal(HttpStatusCode.BadRequest, noService.StatusCode);
        Assert.Equal("at_least_one", (await JsonOf(noService)).GetProperty("errors").GetProperty("serviceIds")[0].GetString());

        // services must match the roles: a Design service needs Designer, an Implementation service needs Implementer
        var mismatch = await admin.PostAsJsonAsync(Admin + "freelancers", Body(["Designer"], implIds));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, mismatch.StatusCode);
        Assert.Equal("service_role_mismatch", await ErrorCode(mismatch));
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync(Admin + "freelancers", Body(["Designer", "Implementer"], [.. designIds, .. implIds]))).StatusCode);

        // unique email and mobile (409); an existing client's email is refused too (BR-01)
        var email = NewEmail();
        var mobile = NewMobile();
        var first = await admin.PostAsJsonAsync(Admin + "freelancers", Body(["Designer"], designIds, mobile, email));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        _userIds.Add((await JsonOf(first)).GetProperty("id").GetGuid());
        var sameEmail = await admin.PostAsJsonAsync(Admin + "freelancers", Body(["Designer"], designIds, email: email.ToUpperInvariant()));
        Assert.Equal(HttpStatusCode.Conflict, sameEmail.StatusCode);
        Assert.Equal("email_already_registered", await ErrorCode(sameEmail));
        var sameMobile = await admin.PostAsJsonAsync(Admin + "freelancers", Body(["Designer"], designIds, mobile));
        Assert.Equal("mobile_already_registered", await ErrorCode(sameMobile));
        var clientEmail = NewEmail();
        await CreateUserAsync("CLIENT", clientEmail);
        var clash = await admin.PostAsJsonAsync(Admin + "freelancers", Body(["Designer"], designIds, email: clientEmail));
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        var asAdmin = await admin.PostAsJsonAsync(Admin + "admins", new { fullName = "qa-p3m2 a", email = clientEmail });
        Assert.Equal(HttpStatusCode.Conflict, asAdmin.StatusCode);
    }

    [Fact]
    public async Task Updating_a_freelancer_replaces_roles_services_cities_with_before_after_audit()
    {
        var (admin, _) = await AdminClientAsync();
        var created = await CreateFreelancerAsync(admin);
        var id = created.GetProperty("id").GetGuid();
        var implIds = await CatalogIdsAsync("IMPLEMENTATION", 2);
        var cities = await CityIdsAsync(2);
        var update = new { fullName = "qa-p3m2 renamed", mobile = (string?)null, preferredLanguage = "AR", bio = "new bio", cityIds = cities, workRoles = new[] { "Implementer" }, serviceIds = implIds };
        var response = await admin.PutAsJsonAsync($"{Admin}freelancers/{id}", update);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonOf(response);
        Assert.Equal(["Implementer"], body.GetProperty("workRoles").EnumerateArray().Select(r => r.GetString()!).ToArray());
        Assert.Equal(2, body.GetProperty("services").GetArrayLength());
        Assert.Equal(2, body.GetProperty("cities").GetArrayLength());
        Assert.Equal("AR", body.GetProperty("preferredLanguage").GetString());

        var audit = await AuditOfAsync(admin, id);
        var row = Assert.Single(audit, a => a.GetProperty("action").GetString() == "FREELANCER_UPDATED");
        Assert.Equal(["DESIGNER"], row.GetProperty("before").GetProperty("workRoles").EnumerateArray().Select(r => r.GetString()!).ToArray());
        Assert.Equal(["IMPLEMENTER"], row.GetProperty("after").GetProperty("workRoles").EnumerateArray().Select(r => r.GetString()!).ToArray());

        // the email cannot change, a role the services do not match is refused, unknown ids are 404
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"{Admin}freelancers/{id}", new { fullName = "x", email = NewEmail(), workRoles = new[] { "Implementer" } })).StatusCode);
        var designIds = await CatalogIdsAsync("DESIGN", 1);
        Assert.Equal("service_role_mismatch", await ErrorCode(await admin.PutAsJsonAsync($"{Admin}freelancers/{id}", new { fullName = "x", workRoles = new[] { "Implementer" }, serviceIds = designIds, cityIds = cities })));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"{Admin}freelancers/{Guid.NewGuid()}", update)).StatusCode);
        // a client id is not a freelancer
        var clientId = await CreateUserAsync("CLIENT");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Admin}freelancers/{clientId}")).StatusCode);
    }

    [Fact]
    public async Task Freelancer_list_filters_by_role_service_city_status_search_workload_and_pages()
    {
        var (admin, _) = await AdminClientAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var designer = await CreateFreelancerAsync(admin, await FreelancerBodyAsync(roles: ["Designer"], name: $"qa-p3m2 {tag} Alpha"));
        var implementer = await CreateFreelancerAsync(admin, new
        {
            fullName = $"qa-p3m2 {tag} Beta",
            email = NewEmail(),
            mobile = NewMobile(),
            workRoles = new[] { "Implementer" },
            serviceIds = await CatalogIdsAsync("IMPLEMENTATION", 1),
            cityIds = await CityIdsAsync(2),
        });
        var dId = designer.GetProperty("id").GetGuid();
        var iId = implementer.GetProperty("id").GetGuid();

        async Task<Guid[]> IdsAsync(string query)
        {
            var page = await JsonOf(await admin.GetAsync($"{Admin}freelancers?q={tag}&{query}"));
            return page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToArray();
        }

        Assert.Equal(2, (await IdsAsync("")).Length);
        Assert.Equal([dId], await IdsAsync("role=Designer"));
        Assert.Equal([iId], await IdsAsync("role=Implementer"));
        Assert.Equal(2, (await IdsAsync("role=Designer&role=Implementer")).Length);
        Assert.Equal([iId], await IdsAsync($"serviceId={(await CatalogIdsAsync("IMPLEMENTATION", 1))[0]}"));
        Assert.Equal([iId], await IdsAsync($"cityId={(await CityIdsAsync(2))[1]}"));
        Assert.Equal(2, (await IdsAsync("status=INVITED")).Length);
        Assert.Empty(await IdsAsync("status=DEACTIVATED"));
        Assert.Equal(2, (await IdsAsync("workloadMax=0")).Length);
        Assert.Empty(await IdsAsync("workloadMin=1"));
        Assert.Empty(await IdsAsync("ratingMin=1"));
        Assert.Equal([dId, iId], await IdsAsync("sort=name"));
        var paged = await JsonOf(await admin.GetAsync($"{Admin}freelancers?q={tag}&pageSize=1&page=2"));
        Assert.Equal(2, paged.GetProperty("total").GetInt32());
        Assert.Single(paged.GetProperty("items").EnumerateArray());
        var row = paged.GetProperty("items")[0];
        Assert.Equal(0, row.GetProperty("openWorkload").GetInt32());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("averageRating").ValueKind);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Admin}freelancers?role=Wizard")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Admin}freelancers?pageSize=1000")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Admin}freelancers?status=Nope")).StatusCode);
    }

    [Fact]
    public async Task Resend_invitation_invalidates_the_old_link_and_is_refused_after_acceptance()
    {
        var (admin, _) = await AdminClientAsync();
        var email = NewEmail();
        var created = await CreateFreelancerAsync(admin, await FreelancerBodyAsync(email));
        var id = created.GetProperty("id").GetGuid();
        var oldToken = factory.LastEmail(email, "invitation")!.Data!["token"];

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"{Admin}freelancers/{id}/resend-invitation", null)).StatusCode);
        var newToken = factory.LastEmail(email, "invitation")!.Data!["token"];
        Assert.NotEqual(oldToken, newToken);
        using var anonymous = ClientWith(null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await anonymous.PostAsJsonAsync(Auth + "invitations/accept", AcceptBody(oldToken))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync(Auth + "invitations/accept", AcceptBody(newToken))).StatusCode);

        var again = await admin.PostAsync($"{Admin}freelancers/{id}/resend-invitation", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
        Assert.Equal("invitation_already_accepted", await ErrorCode(again));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"{Admin}freelancers/{Guid.NewGuid()}/resend-invitation", null)).StatusCode);
        Assert.Contains(await AuditOfAsync(admin, id), a => a.GetProperty("action").GetString() == "INVITATION_RESENT");
    }

    // ---------------------------------------------------------------- deactivation, BR-22

    private async Task<Guid> InsertAssignmentAsync(Guid freelancerId, string state)
    {
        var client = await CreateUserAsync("CLIENT");
        var projectId = Guid.CreateVersion7();
        var serviceId = Guid.CreateVersion7();
        var assignmentId = Guid.CreateVersion7();
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "insert into app.projects (id, reference, client_id, title) values (@p, @ref, @c, 'qa-p3m2'); " +
            "insert into app.project_services (id, project_id, service_no, reference, catalog_service_id, service_type) " +
            "select @s, @p, 1, @sref, id, service_type from app.catalog_services order by code limit 1; " +
            "insert into app.service_assignments (id, project_service_id, project_id, freelancer_id, assignment_type, state) values (@a, @s, @p, @f, 'ADMIN_ASSIGNMENT', @state)", connection);
        var reference = "QA" + Guid.NewGuid().ToString("N")[..10];
        command.Parameters.AddWithValue("p", projectId);
        command.Parameters.AddWithValue("ref", reference);
        command.Parameters.AddWithValue("c", client);
        command.Parameters.AddWithValue("s", serviceId);
        command.Parameters.AddWithValue("sref", reference + "-S01");
        command.Parameters.AddWithValue("a", assignmentId);
        command.Parameters.AddWithValue("f", freelancerId);
        command.Parameters.AddWithValue("state", state);
        await command.ExecuteNonQueryAsync();
        return assignmentId;
    }

    [Fact]
    public async Task BR22_a_freelancer_with_active_assignments_cannot_be_deactivated_until_they_end()
    {
        var (admin, _) = await AdminClientAsync();
        var (id, _, _, _) = await ActiveFreelancerAsync(admin);
        var assignmentId = await InsertAssignmentAsync(id, "ACTIVE");

        var detail = await JsonOf(await admin.GetAsync($"{Admin}freelancers/{id}"));
        Assert.Equal(1, detail.GetProperty("openWorkload").GetInt32());   // from v_freelancer_overview
        Assert.Equal(1, (await JsonOf(await admin.GetAsync($"{Admin}freelancers?workloadMin=1&pageSize=100"))).GetProperty("items").EnumerateArray().Count(i => i.GetProperty("id").GetGuid() == id));

        var blocked = await admin.PostAsync($"{Admin}freelancers/{id}/deactivate", null);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("freelancer_has_active_assignments", await ErrorCode(blocked));
        Assert.Equal("ACTIVE", (await JsonOf(await admin.GetAsync($"{Admin}freelancers/{id}"))).GetProperty("status").GetString());

        await using (var connection = await OpenAsync())
        await using (var end = new NpgsqlCommand("update app.service_assignments set state = 'WITHDRAWN', ended_at = now(), end_reason = 'SERVICE_CANCELLED' where id = @a", connection))
        {
            end.Parameters.AddWithValue("a", assignmentId);
            await end.ExecuteNonQueryAsync();
        }

        var done = await admin.PostAsJsonAsync($"{Admin}freelancers/{id}/deactivate", new { reason = "qa-p3m2 left" });
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.Equal("DEACTIVATED", (await JsonOf(done)).GetProperty("status").GetString());
        var audit = await AuditOfAsync(admin, id);
        var row = Assert.Single(audit, a => a.GetProperty("action").GetString() == "USER_DEACTIVATED");
        Assert.Equal("qa-p3m2 left", row.GetProperty("reason").GetString());
        Assert.Equal("ACTIVE", row.GetProperty("before").GetProperty("status").GetString());
        Assert.Equal("DEACTIVATED", row.GetProperty("after").GetProperty("status").GetString());

        // idempotent, then reactivate
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}freelancers/{id}/deactivate", null)).StatusCode);
        Assert.Single((await AuditOfAsync(admin, id)), a => a.GetProperty("action").GetString() == "USER_DEACTIVATED");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}freelancers/{id}/reactivate", null)).StatusCode);
        Assert.Equal("ACTIVE", (await JsonOf(await admin.GetAsync($"{Admin}freelancers/{id}"))).GetProperty("status").GetString());
        Assert.Contains(await AuditOfAsync(admin, id), a => a.GetProperty("action").GetString() == "USER_REACTIVATED");
    }

    // ---------------------------------------------------------------- FR-16: refused on every sign-in path

    private async Task AssertDeactivatedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("account_deactivated", await ErrorCode(response));
    }

    private async Task<(HttpClient Admin, Guid Id, string Email, string Mobile, JsonElement Tokens)> DeactivatedFreelancerAsync()
    {
        var (admin, _) = await AdminClientAsync();
        var (id, email, mobile, tokens) = await ActiveFreelancerAsync(admin);
        return (admin, id, email, mobile, tokens);
    }

    [Fact]
    public async Task Deactivation_ends_sessions_and_the_access_token_stops_working()
    {
        var (admin, id, _, _, tokens) = await DeactivatedFreelancerAsync();
        var access = tokens.GetProperty("accessToken").GetString()!;
        using var freelancer = ClientWith(access);
        Assert.Equal(HttpStatusCode.OK, (await freelancer.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}freelancers/{id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await freelancer.GetAsync("/api/v1/me")).StatusCode);
        await using var connection = await OpenAsync();
        await using var open = new NpgsqlCommand("select count(*) from app.refresh_tokens where user_id = @u and revoked_at is null", connection);
        open.Parameters.AddWithValue("u", id);
        Assert.Equal(0L, await open.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Deactivated_user_is_refused_by_email_sign_in_but_a_wrong_password_learns_nothing()
    {
        var (admin, id, email, _, _) = await DeactivatedFreelancerAsync();
        await admin.PostAsync($"{Admin}freelancers/{id}/deactivate", null);
        using var anonymous = ClientWith(null);
        await AssertDeactivatedAsync(await anonymous.PostAsJsonAsync(Auth + "login/email", new { email, password = Password }));
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(Auth + "login/email", new { email, password = "Wrong-Passw0rd" })).StatusCode);
    }

    [Fact]
    public async Task Deactivated_user_is_refused_by_refresh()
    {
        var (admin, id, _, _, tokens) = await DeactivatedFreelancerAsync();
        await admin.PostAsync($"{Admin}freelancers/{id}/deactivate", null);
        using var anonymous = ClientWith(null);
        await AssertDeactivatedAsync(await anonymous.PostAsJsonAsync(Auth + "refresh", new { refreshToken = tokens.GetProperty("refreshToken").GetString() }));
    }

    [Fact]
    public async Task Deactivated_user_is_refused_by_otp_sign_in()
    {
        var (admin, id, _, mobile, _) = await DeactivatedFreelancerAsync();
        using var anonymous = ClientWith(null);
        Assert.Equal(HttpStatusCode.Accepted, (await anonymous.PostAsJsonAsync(Auth + "otp/request", new { mobile })).StatusCode);
        var code = factory.LastSms(mobile, "otp-sign-in")!.Data!["code"];
        await admin.PostAsync($"{Admin}freelancers/{id}/deactivate", null);
        await AssertDeactivatedAsync(await anonymous.PostAsJsonAsync(Auth + "otp/verify", new { mobile, code, clientType = "mobile" }));
    }

    [Fact]
    public async Task Deactivated_user_is_refused_by_google_and_apple_sign_in()
    {
        var (admin, id, email, _, _) = await DeactivatedFreelancerAsync();
        await admin.PostAsync($"{Admin}freelancers/{id}/deactivate", null);
        using var anonymous = ClientWith(null);
        var google = factory.Idp.Mint("g-" + Guid.NewGuid().ToString("N"), ApiFactory.GoogleWebClientId, email: email, emailVerified: true, name: "qa-p3m2");
        await AssertDeactivatedAsync(await anonymous.PostAsJsonAsync(Auth + "external/google", new { idToken = google, clientType = "mobile" }));
        var nonce = Guid.NewGuid().ToString("N");
        var apple = factory.Idp.Mint("a-" + Guid.NewGuid().ToString("N"), ApiFactory.AppleBundleId, Platform.TestSupport.TestIdentityProvider.AppleIssuer, email, true, nonce, false);
        await AssertDeactivatedAsync(await anonymous.PostAsJsonAsync(Auth + "external/apple", new { idToken = apple, nonce, clientType = "mobile" }));
    }

    [Fact]
    public async Task Deactivated_user_is_refused_by_the_invitation_link()
    {
        var (admin, _) = await AdminClientAsync();
        var email = NewEmail();
        var created = await CreateFreelancerAsync(admin, await FreelancerBodyAsync(email));
        var id = created.GetProperty("id").GetGuid();
        var token = factory.LastEmail(email, "invitation")!.Data!["token"];
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}freelancers/{id}/deactivate", null)).StatusCode);
        using var anonymous = ClientWith(null);
        await AssertDeactivatedAsync(await anonymous.PostAsJsonAsync(Auth + "invitations/accept", AcceptBody(token)));
        // and an invitation cannot be resent to a deactivated account
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync($"{Admin}freelancers/{id}/resend-invitation", null)).StatusCode);
    }

    // ---------------------------------------------------------------- admins

    [Fact]
    public async Task Admin_invite_accept_mfa_and_deactivation_rules_including_mfa_verify_refusal()
    {
        var (admin, adminId) = await AdminClientAsync();
        var email = NewEmail();
        var invited = await admin.PostAsJsonAsync(Admin + "admins", new { fullName = "qa-p3m2 admin", email, preferredLanguage = "EN" });
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        var invitedBody = await JsonOf(invited);
        var newId = invitedBody.GetProperty("id").GetGuid();
        _userIds.Add(newId);
        Assert.Equal("INVITED", invitedBody.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(Admin + "admins", new { fullName = "dup", email })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Admin + "admins", new { fullName = "", email = "x" })).StatusCode);

        var listed = await JsonOf(await admin.GetAsync($"{Admin}admins?status=INVITED&q={Uri.EscapeDataString(email[..20])}"));
        Assert.Contains(listed.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetGuid() == newId);

        // accepting the invitation continues with the second factor for an admin
        using var anonymous = ClientWith(null);
        var accepted = await anonymous.PostAsJsonAsync(Auth + "invitations/accept", AcceptBody(factory.LastEmail(email, "invitation")!.Data!["token"]));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.True((await JsonOf(accepted)).GetProperty("mfaRequired").GetBoolean());

        // self: refused; resend after acceptance: refused; another admin: deactivated
        var self = await admin.PostAsync($"{Admin}admins/{adminId}/deactivate", null);
        Assert.Equal(HttpStatusCode.Conflict, self.StatusCode);
        Assert.Equal("cannot_deactivate_self", await ErrorCode(self));
        Assert.DoesNotContain(await AuditOfAsync(admin, adminId), a => a.GetProperty("action").GetString() == "USER_DEACTIVATED");
        Assert.Equal("invitation_already_accepted", await ErrorCode(await admin.PostAsync($"{Admin}admins/{newId}/resend-invitation", null)));

        // FR-16 on the second factor: password step done, then the account is deactivated, then the code is entered
        var login = await JsonOf(await anonymous.PostAsJsonAsync(Auth + "login/email", new { email, password = Password, clientType = "mobile" }));
        var mfaToken = login.GetProperty("mfaToken").GetString();
        var code = factory.LastEmail(email, "admin-mfa")!.Data!["code"];
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}admins/{newId}/deactivate", new StringContent("{\"reason\":\"qa-p3m2\"}", System.Text.Encoding.UTF8, "application/json"))).StatusCode);
        await AssertDeactivatedAsync(await anonymous.PostAsJsonAsync(Auth + "mfa/verify", new { mfaToken, code }));
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}admins/{newId}/reactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"{Admin}admins/{Guid.NewGuid()}/deactivate", null)).StatusCode);
        var actions = (await AuditOfAsync(admin, newId)).Select(a => a.GetProperty("action").GetString()!).ToArray();
        Assert.Equal(["ADMIN_CREATED", "USER_DEACTIVATED", "USER_REACTIVATED"], actions);
    }

    // ---------------------------------------------------------------- clients

    [Fact]
    public async Task Client_list_search_status_detail_deactivate_and_reactivate()
    {
        var (admin, _) = await AdminClientAsync();
        var email = NewEmail();
        var clientId = await CreateUserAsync("CLIENT", email, NewMobile());
        var otherId = await CreateUserAsync("CLIENT");
        var key = Uri.EscapeDataString(email[..19]);

        var found = await JsonOf(await admin.GetAsync($"{Admin}clients?q={key}"));
        Assert.Equal(clientId, Assert.Single(found.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"{Admin}clients?page=1&pageSize=5")).StatusCode);   // the old call still works
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Admin}clients?status=Nope")).StatusCode);

        var detail = await JsonOf(await admin.GetAsync($"{Admin}clients/{clientId}"));
        Assert.Equal(email, detail.GetProperty("email").GetString());
        Assert.Equal("ACTIVE", detail.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Object, detail.GetProperty("projectCounts").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Admin}clients/{Guid.NewGuid()}")).StatusCode);
        // a freelancer is not a client
        var (fid, _, _, _) = await ActiveFreelancerAsync(admin);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Admin}clients/{fid}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"{Admin}clients/{clientId}/deactivate", new { reason = "qa-p3m2 abuse" })).StatusCode);
        Assert.Equal(clientId, Assert.Single((await JsonOf(await admin.GetAsync($"{Admin}clients?status=DEACTIVATED&q={key}"))).GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        using var anonymous = ClientWith(null);
        await AssertDeactivatedAsync(await anonymous.PostAsJsonAsync(Auth + "login/email", new { email, password = Password }));
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}clients/{clientId}/reactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync(Auth + "login/email", new { email, password = Password })).StatusCode);
        Assert.Equal(["USER_DEACTIVATED", "USER_REACTIVATED"], (await AuditOfAsync(admin, clientId)).Select(a => a.GetProperty("action").GetString()!).ToArray());
        _ = otherId;
    }
}
