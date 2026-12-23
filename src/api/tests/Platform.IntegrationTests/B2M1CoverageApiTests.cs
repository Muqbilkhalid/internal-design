using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Application;

namespace Platform.IntegrationTests;

/// <summary>B2 M1 t3: full flow, file access of an assigned freelancer, stale version, idempotency on actions and authorization of every new route against dsr_dev. Users are qa-p5m1t3-* and are removed afterwards.</summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class B2M1CoverageApiTests(ApiFactory factory) : IAsyncLifetime
{
    private readonly List<Guid> _userIds = [];
    private const string Reason = "A valid reason for this action";

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var c = await OpenAsync();
        var target = new NpgsqlConnectionStringBuilder(c.ConnectionString);
        if (target.Host is not ("localhost" or "127.0.0.1" or "::1") || !target.Database!.EndsWith("_dev", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Refusing test clean-up outside localhost *_dev.");
        }

        await using var tx = await c.BeginTransactionAsync();
        const string sql = """
            alter table app.service_status_history disable trigger trg_service_status_history_append_only;
            alter table app.assignment_history disable trigger trg_assignment_history_append_only;
            alter table app.audit_log disable trigger trg_audit_log_append_only;
            create temp table p as select id from app.projects where client_id = any(@ids);
            delete from app.assignment_history where project_id in (select id from p);
            delete from app.service_status_history where project_id in (select id from p);
            delete from app.audit_log where actor_user_id = any(@ids) or project_id in (select id from p);
            alter table app.service_status_history enable trigger trg_service_status_history_append_only;
            alter table app.assignment_history enable trigger trg_assignment_history_append_only;
            alter table app.audit_log enable trigger trg_audit_log_append_only;
            update app.project_services set current_assignment_id = null, current_freelancer_id = null, linked_design_service_id = null, status = 'CANCELLED', cancelled_at = now(), resume_status = null, awaiting_return_status = null where project_id in (select id from p);
            delete from app.service_assignments where project_id in (select id from p);
            delete from app.project_references where project_id in (select id from p);
            delete from app.files where uploaded_by = any(@ids);
            delete from app.project_services where project_id in (select id from p);
            delete from app.project_spaces where project_id in (select id from p);
            delete from app.project_styles where project_id in (select id from p);
            delete from app.projects where id in (select id from p);
            delete from app.freelancer_services where freelancer_id = any(@ids);
            delete from app.freelancer_work_roles where freelancer_id = any(@ids);
            delete from app.freelancer_profiles where user_id = any(@ids);
            delete from app.idempotency_keys where user_id = any(@ids);
            delete from app.role_grants where user_id = any(@ids);
            delete from app.users where id = any(@ids);
            """;
        await using var cmd = new NpgsqlCommand(sql, c, tx);
        cmd.Parameters.AddWithValue("ids", _userIds.ToArray());
        await cmd.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var c = new NpgsqlConnection(factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("Migrator"));
        await c.OpenAsync();
        return c;
    }

    private async Task<(HttpClient Http, Guid Id)> UserAsync(string role, string? workRole = null, string? catalogId = null)
    {
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var email = $"qa-p5m1t3-{id:N}@test.local";
        await using (var c = await OpenAsync())
        {
            var sql = "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, security_stamp, preferred_language) " +
                      "values (@id, @id::text, @id::text, 'qa-p5m1t3 Name', @e, @ne, true, 'x', 'EN'); insert into app.role_grants (id, user_id, role) values (@g, @id, @r);";
            if (workRole is not null)
            {
                sql += "insert into app.freelancer_profiles (user_id) values (@id); insert into app.freelancer_work_roles (freelancer_id, work_role) values (@id, @w);" +
                       "insert into app.freelancer_services (freelancer_id, catalog_service_id) values (@id, @cs);";
            }

            await using var cmd = new NpgsqlCommand(sql, c);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("e", email);
            cmd.Parameters.AddWithValue("ne", email.ToUpperInvariant());
            cmd.Parameters.AddWithValue("g", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("r", role);
            if (workRole is not null)
            {
                cmd.Parameters.AddWithValue("w", workRole);
                cmd.Parameters.AddWithValue("cs", Guid.Parse(catalogId!));
            }

            await cmd.ExecuteNonQueryAsync();
        }

        var client = factory.CreateClient();
        var token = factory.Services.GetRequiredService<JwtTokenService>().CreateAccessToken(id, [char.ToUpperInvariant(role[0]) + role[1..].ToLowerInvariant()], "EN", role == "ADMIN" ? ["pwd", "mfa"] : ["pwd"]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, id);
    }

    private static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string> Code(HttpResponseMessage r) => (await J(r)).GetProperty("code").GetString()!;

    private async Task<string> LookupIdAsync(HttpClient c, string type) => (await J(await c.GetAsync($"/api/v1/lookups/{type}")))[0].GetProperty("id").GetString()!;

    private static async Task<string> CatalogIdAsync(HttpClient c, string code)
    {
        var all = await J(await c.GetAsync("/api/v1/catalog/services"));
        return all.EnumerateArray().First(s => s.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;
    }

    private async Task<string> NewProjectAsync(HttpClient client)
    {
        var body = new
        {
            title = "Villa",
            propertyTypeId = await LookupIdAsync(client, "property-types"),
            cityId = await LookupIdAsync(client, "cities"),
            totalAreaM2 = 250,
            requirements = "Modern living room",
        };
        return (await J(await client.PostAsJsonAsync("/api/v1/projects", body))).GetProperty("id").GetString()!;
    }

    private async Task<(string Project, string Service)> SubmittedAsync(HttpClient client, string catalogCode)
    {
        var p = await NewProjectAsync(client);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/projects/{p}/services", new { catalogServiceId = await CatalogIdAsync(client, catalogCode) })).StatusCode);
        var submitted = await J(await client.PostAsync($"/api/v1/projects/{p}/submit", null));
        return (p, submitted.GetProperty("services")[0].GetProperty("id").GetString()!);
    }

    private static Task<HttpResponseMessage> Act(HttpClient c, string service, string action, object? body = null)
        => c.PostAsJsonAsync($"/api/v1/services/{service}/actions/{action}", body ?? new { });

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private static MultipartFormDataContent Upload()
    {
        var file = new ByteArrayContent(Png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { file, "file", "room.png" }, { new StringContent("project_reference"), "purpose" } };
    }

    [Fact]
    public async Task Full_flow_shows_every_timeline_row_and_only_the_assigned_freelancer_downloads_the_file()
    {
        var (client, _) = await UserAsync("CLIENT");
        var (admin, _) = await UserAsync("ADMIN");
        var d1 = await CatalogIdAsync(client, "D-01");
        var (fl, flId) = await UserAsync("FREELANCER", "DESIGNER", d1);
        var (other, _) = await UserAsync("FREELANCER", "DESIGNER", d1);
        var p = await NewProjectAsync(client);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/projects/{p}/services", new { catalogServiceId = d1 })).StatusCode);
        var fileId = (await J(await client.PostAsync("/api/v1/files", Upload()))).GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/projects/{p}/references", new { fileId })).StatusCode);
        var submitted = await J(await client.PostAsync($"/api/v1/projects/{p}/submit", null));
        var service = submitted.GetProperty("services")[0].GetProperty("id").GetString()!;
        Assert.Equal("ACTIVE", submitted.GetProperty("status").GetString());

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode);
        Assert.Contains((await fl.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });

        await Act(admin, service, "assign", new { freelancerId = flId });
        await Act(fl, service, "accept");
        Assert.Equal(HttpStatusCode.OK, (await fl.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode);
        Assert.Contains((await other.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });

        var history = (await J(await admin.GetAsync($"/api/v1/services/{service}/history?order=asc"))).EnumerateArray().ToList();
        var codes = history.Where(e => e.GetProperty("kind").GetString() != "ASSIGNMENT").Select(e => e.GetProperty("transitionCode").GetString()).ToList();
        Assert.Equal("T-01,T-03,T-04", string.Join(",", codes.Take(3)));
        Assert.Contains(history, e => e.GetProperty("kind").GetString() == "ASSIGNMENT");
        Assert.Equal("ACTIVE", (await J(await client.GetAsync($"/api/v1/projects/{p}"))).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Stale_version_gives_409_status_changed_and_an_idempotency_key_replays_the_action()
    {
        var (client, _) = await UserAsync("CLIENT");
        var (admin, _) = await UserAsync("ADMIN");
        var d1 = await CatalogIdAsync(client, "D-01");
        var (fl, flId) = await UserAsync("FREELANCER", "DESIGNER", d1);
        var (_, fl2Id) = await UserAsync("FREELANCER", "DESIGNER", d1);
        var (_, service) = await SubmittedAsync(client, "D-01");

        var version = (await J(await admin.GetAsync($"/api/v1/services/{service}"))).GetProperty("version").GetString();
        Assert.Equal(HttpStatusCode.OK, (await Act(admin, service, "assign", new { freelancerId = flId, version })).StatusCode);
        var stale = await Act(admin, service, "reassign", new { freelancerId = fl2Id, reason = Reason, version });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("status_changed", await Code(stale));

        var key = Guid.NewGuid().ToString();
        using var first = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/services/{service}/actions/accept") { Content = JsonContent.Create(new { }) };
        first.Headers.Add("Idempotency-Key", key);
        Assert.Equal(HttpStatusCode.OK, (await fl.SendAsync(first)).StatusCode);
        using var second = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/services/{service}/actions/accept") { Content = JsonContent.Create(new { }) };
        second.Headers.Add("Idempotency-Key", key);
        var replay = await fl.SendAsync(second);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);   // replayed, not 409 offer_not_pending
        Assert.Equal("IN_PROGRESS", (await J(replay)).GetProperty("status").GetString());
        var t04 = (await J(await admin.GetAsync($"/api/v1/services/{service}/history"))).EnumerateArray().Count(e => e.GetProperty("transitionCode").ValueKind == JsonValueKind.String && e.GetProperty("transitionCode").GetString() == "T-04");
        Assert.Equal(1, t04);
    }

    private enum R { Client, Freelancer, Admin }

    private static readonly (string Method, string Route, R[] Allowed)[] Routes =
    [
        ("GET", "/api/v1/services", [R.Client, R.Freelancer, R.Admin]),
        ("GET", "/api/v1/services/{s}", [R.Client, R.Freelancer, R.Admin]),
        ("GET", "/api/v1/services/{s}/history", [R.Client, R.Freelancer, R.Admin]),
        ("GET", "/api/v1/projects/{p}/history", [R.Client, R.Freelancer, R.Admin]),
        ("GET", "/api/v1/admin/queue", [R.Admin]),
        ("GET", "/api/v1/admin/services/{s}/candidates", [R.Admin]),
        ("POST", "/api/v1/services/{s}/actions/assign", [R.Admin]),
        ("POST", "/api/v1/services/{s}/actions/reassign", [R.Admin]),
        ("POST", "/api/v1/services/{s}/actions/hold", [R.Admin]),
        ("POST", "/api/v1/services/{s}/actions/resume", [R.Admin]),
        ("POST", "/api/v1/services/{s}/actions/unlink-design", [R.Admin]),
        ("POST", "/api/v1/services/{s}/actions/cancel", [R.Client, R.Admin]),
        ("GET", "/api/v1/freelancer/offers", [R.Freelancer]),
        ("POST", "/api/v1/services/{s}/actions/accept", [R.Freelancer]),
        ("POST", "/api/v1/services/{s}/actions/decline", [R.Freelancer]),
        ("POST", "/api/v1/projects", [R.Client]),
        ("PUT", "/api/v1/projects/{p}", [R.Client]),
        ("DELETE", "/api/v1/projects/{p}", [R.Client]),
        ("POST", "/api/v1/projects/{p}/submit", [R.Client]),
        ("POST", "/api/v1/projects/{p}/services", [R.Client]),
        ("PUT", "/api/v1/projects/{p}/services/{s}", [R.Client]),
        ("DELETE", "/api/v1/projects/{p}/services/{s}", [R.Client]),
        ("POST", "/api/v1/projects/{p}/references", [R.Client]),
        ("DELETE", "/api/v1/projects/{p}/references/{s}", [R.Client]),
        ("GET", "/api/v1/files/{s}", [R.Client, R.Freelancer, R.Admin]),
        ("GET", "/api/v1/files/{s}/url", [R.Client, R.Freelancer, R.Admin]),
        ("GET", "/api/v1/files/{s}/content", [R.Client, R.Freelancer, R.Admin]),
    ];

    private static async Task<HttpStatusCode> Call(HttpClient c, string method, string route, string p, string s)
    {
        using var req = new HttpRequestMessage(new HttpMethod(method), route.Replace("{p}", p).Replace("{s}", s));
        if (method is "POST" or "PUT")
        {
            req.Content = JsonContent.Create(new { });
        }

        using var res = await c.SendAsync(req);
        return res.StatusCode;
    }

    [Fact]
    public async Task Every_new_route_refuses_anonymous_users_the_wrong_role_and_other_peoples_records()
    {
        var (client, _) = await UserAsync("CLIENT");
        var (otherClient, _) = await UserAsync("CLIENT");
        var (admin, _) = await UserAsync("ADMIN");
        var d1 = await CatalogIdAsync(client, "D-01");
        var (fl, flId) = await UserAsync("FREELANCER", "DESIGNER", d1);
        var (otherFl, _) = await UserAsync("FREELANCER", "DESIGNER", d1);
        var (project, service) = await SubmittedAsync(client, "D-01");
        await Act(admin, service, "assign", new { freelancerId = flId });
        var anon = factory.CreateClient();
        var byRole = new Dictionary<R, HttpClient> { [R.Client] = client, [R.Freelancer] = fl, [R.Admin] = admin };
        var failures = new List<string>();

        foreach (var (method, route, allowed) in Routes)
        {
            var anonCode = await Call(anon, method, route, project, service);
            if (anonCode != HttpStatusCode.Unauthorized)
            {
                failures.Add($"anon {method} {route} = {(int)anonCode}");
            }

            foreach (var (role, http) in byRole.Where(kv => !allowed.Contains(kv.Key)))
            {
                var code = await Call(http, method, route, project, service);
                if (code != HttpStatusCode.Forbidden)
                {
                    failures.Add($"{role} {method} {route} = {(int)code}");
                }
            }

            if (route.Contains("/files/") || (!route.Contains("{p}") && !route.Contains("{s}")))
            {
                continue;
            }

            foreach (var (name, http, role) in new[] { ("otherClient", otherClient, R.Client), ("otherFreelancer", otherFl, R.Freelancer) })
            {
                if (!allowed.Contains(role))
                {
                    continue;
                }

                var code = await Call(http, method, route, project, service);
                if (code is not (HttpStatusCode.NotFound or HttpStatusCode.Forbidden))
                {
                    failures.Add($"{name} {method} {route} = {(int)code}");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }
}
