using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Application;

namespace Platform.IntegrationTests;

/// <summary>B2 M1 t2: assign, accept, decline, hold, resume, cancel, reassign, queue, role-shaped views and timelines against dsr_dev. Users are qa-p5m1t2-* and are removed afterwards.</summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class B2WorkflowApiTests(ApiFactory factory) : IAsyncLifetime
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
        var email = $"qa-p5m1t2-{id:N}@test.local";
        await using (var c = await OpenAsync())
        {
            var sql = "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, security_stamp, preferred_language) " +
                      "values (@id, @id::text, @id::text, 'qa-p5m1t2 Name', @e, @ne, true, 'x', 'EN'); insert into app.role_grants (id, user_id, role) values (@g, @id, @r);";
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

    /// <summary>A submitted project with one D-01 service; returns the project id and service id.</summary>
    private async Task<(string Project, string Service)> SubmittedAsync(HttpClient client, params string[] catalogCodes)
    {
        var body = new
        {
            title = "Villa",
            propertyTypeId = await LookupIdAsync(client, "property-types"),
            cityId = await LookupIdAsync(client, "cities"),
            totalAreaM2 = 250,
            requirements = "Modern living room",
        };
        var p = (await J(await client.PostAsJsonAsync("/api/v1/projects", body))).GetProperty("id").GetString()!;
        foreach (var code in catalogCodes)
        {
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/projects/{p}/services", new { catalogServiceId = await CatalogIdAsync(client, code) })).StatusCode);
        }

        var submitted = await J(await client.PostAsync($"/api/v1/projects/{p}/submit", null));
        return (p, submitted.GetProperty("services")[0].GetProperty("id").GetString()!);
    }

    private static Task<HttpResponseMessage> Act(HttpClient c, string service, string action, object? body = null)
        => c.PostAsJsonAsync($"/api/v1/services/{service}/actions/{action}", body ?? new { });

    [Fact]
    public async Task Assign_accept_hold_resume_cancel_with_history_and_hidden_name()
    {
        var (client, _) = await UserAsync("CLIENT");
        var (admin, _) = await UserAsync("ADMIN");
        var d1 = await CatalogIdAsync(client, "D-01");
        var (fl, flId) = await UserAsync("FREELANCER", "DESIGNER", d1);
        var (project, service) = await SubmittedAsync(client, "D-01");

        // queue + candidates
        // filter by this test's project: the shared dev database holds other QA services (P5M5 run)
        var queue = await J(await admin.GetAsync($"/api/v1/admin/queue?projectId={project}"));
        Assert.Contains(queue.GetProperty("items").EnumerateArray(), s => s.GetProperty("id").GetString() == service);
        var candidates = await J(await admin.GetAsync($"/api/v1/admin/services/{service}/candidates"));
        Assert.Contains(candidates.EnumerateArray(), c => c.GetProperty("id").GetString() == flId.ToString());

        // eligibility: an implementer-only / unrelated user is refused
        var (wrong, wrongId) = await UserAsync("FREELANCER", "IMPLEMENTER", d1);
        var refused = await Act(admin, service, "assign", new { freelancerId = wrongId });
        Assert.Equal("freelancer_not_eligible", await Code(refused));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);

        // role checks
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(client, service, "assign", new { freelancerId = flId })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(fl, service, "assign", new { freelancerId = flId })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(admin, service, "accept")).StatusCode);   // nobody accepts for the freelancer
        Assert.Equal(HttpStatusCode.NotFound, (await Act(fl, service, "accept")).StatusCode);     // not offered to them yet

        var assigned = await Act(admin, service, "assign", new { freelancerId = flId });
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        Assert.Equal("PENDING_ACCEPTANCE", (await J(assigned)).GetProperty("status").GetString());
        Assert.Equal("service_not_submitted", await Code(await Act(admin, service, "assign", new { freelancerId = flId })));

        // the client never sees the offered freelancer
        var clientView = await J(await client.GetAsync($"/api/v1/services/{service}"));
        Assert.Equal(JsonValueKind.Null, clientView.GetProperty("currentFreelancer").ValueKind);
        var adminView = await J(await admin.GetAsync($"/api/v1/services/{service}"));
        Assert.Equal(flId.ToString(), adminView.GetProperty("currentFreelancer").GetProperty("id").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await wrong.GetAsync($"/api/v1/services/{service}")).StatusCode);
        Assert.Contains((await J(await fl.GetAsync("/api/v1/freelancer/offers"))).GetProperty("items").EnumerateArray(), s => s.GetProperty("id").GetString() == service);
        Assert.Equal(HttpStatusCode.OK, (await fl.GetAsync($"/api/v1/projects/{project}")).StatusCode);

        // accept
        var accepted = await Act(fl, service, "accept");
        Assert.Equal("IN_PROGRESS", (await J(accepted)).GetProperty("status").GetString());
        Assert.Equal("offer_not_pending", await Code(await Act(fl, service, "accept")));
        clientView = await J(await client.GetAsync($"/api/v1/services/{service}"));
        Assert.Equal(flId.ToString(), clientView.GetProperty("currentFreelancer").GetProperty("id").GetString());

        // client cannot cancel after work started; project edit is locked
        Assert.Equal("cancel_not_allowed_after_work_started", await Code(await Act(client, service, "cancel", new { reason = Reason })));

        // hold / resume
        Assert.Equal("validation_failed", await Code(await Act(admin, service, "hold", new { })));
        Assert.Equal("service_not_on_hold", await Code(await Act(admin, service, "resume")));
        Assert.Equal("ON_HOLD", (await J(await Act(admin, service, "hold", new { reason = Reason }))).GetProperty("status").GetString());
        Assert.Equal("service_not_holdable", await Code(await Act(admin, service, "hold", new { reason = Reason })));
        Assert.Equal("IN_PROGRESS", (await J(await Act(admin, service, "resume"))).GetProperty("status").GetString());

        // timelines: admin sees assignment events, client does not
        var adminHistory = await J(await admin.GetAsync($"/api/v1/services/{service}/history"));
        Assert.Contains(adminHistory.EnumerateArray(), e => e.GetProperty("kind").GetString() == "ASSIGNMENT" && e.GetProperty("eventType").GetString() == "ACCEPTED");
        var clientHistory = await J(await client.GetAsync($"/api/v1/projects/{project}/history?order=asc"));
        Assert.DoesNotContain(clientHistory.EnumerateArray(), e => e.GetProperty("kind").GetString() == "ASSIGNMENT");
        Assert.Equal("T-01", clientHistory[0].GetProperty("transitionCode").GetString());

        // admin cancel at any time -> project derived CANCELLED
        Assert.Equal("CANCELLED", (await J(await Act(admin, service, "cancel", new { reason = Reason }))).GetProperty("status").GetString());
        Assert.Equal("service_final", await Code(await Act(admin, service, "cancel", new { reason = Reason })));
        Assert.Equal("CANCELLED", (await J(await client.GetAsync($"/api/v1/projects/{project}"))).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Decline_goes_back_to_the_queue_and_reassign_moves_the_offer()
    {
        var (client, _) = await UserAsync("CLIENT");
        var (admin, _) = await UserAsync("ADMIN");
        var d1 = await CatalogIdAsync(client, "D-01");
        var (fl, flId) = await UserAsync("FREELANCER", "DESIGNER", d1);
        var (fl2, fl2Id) = await UserAsync("FREELANCER", "DESIGNER", d1);
        var (project, service) = await SubmittedAsync(client, "D-01");

        await Act(admin, service, "assign", new { freelancerId = flId });
        Assert.Equal("validation_failed", await Code(await Act(fl, service, "decline", new { reason = "short" })));
        Assert.Equal(HttpStatusCode.NotFound, (await Act(fl2, service, "decline", new { reason = Reason })).StatusCode);
        var declined = await Act(fl, service, "decline", new { reason = Reason });
        Assert.Equal("SUBMITTED", (await J(declined)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await fl.GetAsync($"/api/v1/services/{service}")).StatusCode);   // access ends at once

        // the client's timeline hides the decline
        var clientHistory = await J(await client.GetAsync($"/api/v1/services/{service}/history"));
        Assert.DoesNotContain(clientHistory.EnumerateArray(), e => e.GetProperty("transitionCode").GetString() == "T-05");
        var candidates = await J(await admin.GetAsync($"/api/v1/admin/services/{service}/candidates"));
        Assert.Equal(1, candidates.EnumerateArray().First(c => c.GetProperty("id").GetString() == flId.ToString()).GetProperty("pastDeclines").GetInt32());

        // assign again, reassign to the other freelancer
        await Act(admin, service, "assign", new { freelancerId = flId });
        Assert.Equal("same_freelancer", await Code(await Act(admin, service, "reassign", new { freelancerId = flId, reason = Reason })));
        var reassigned = await Act(admin, service, "reassign", new { freelancerId = fl2Id, reason = Reason });
        Assert.Equal(HttpStatusCode.OK, reassigned.StatusCode);
        Assert.Equal(fl2Id.ToString(), (await J(reassigned)).GetProperty("currentFreelancer").GetProperty("id").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Act(fl, service, "accept")).StatusCode);
        Assert.Equal("IN_PROGRESS", (await J(await Act(fl2, service, "accept"))).GetProperty("status").GetString());

        // P5M5-5 (BR-27): the current freelancer sees the whole status history; the other freelancer's name and the decline/reassign reasons are hidden
        var adminRows = (await J(await admin.GetAsync($"/api/v1/services/{service}/history"))).EnumerateArray().Count(e => e.GetProperty("kind").GetString() == "STATUS");
        var flRows = (await J(await fl2.GetAsync($"/api/v1/services/{service}/history"))).EnumerateArray().Where(e => e.GetProperty("kind").GetString() == "STATUS").ToList();
        Assert.Equal(adminRows, flRows.Count);
        Assert.DoesNotContain(flRows, e => e.GetProperty("freelancerId").ValueKind != System.Text.Json.JsonValueKind.Null && e.GetProperty("freelancerId").GetString() == flId.ToString());
        Assert.DoesNotContain(flRows, e => e.GetProperty("freelancerName").ValueKind != System.Text.Json.JsonValueKind.Null && e.GetProperty("freelancerName").GetString() != (e.GetProperty("freelancerId").GetString() == fl2Id.ToString() ? e.GetProperty("freelancerName").GetString() : null));
        Assert.DoesNotContain(flRows, e => new[] { "T-03", "T-05", "T-21" }.Contains(e.GetProperty("transitionCode").GetString()) && e.GetProperty("freelancerId").GetString() != fl2Id.ToString() && e.GetProperty("reason").ValueKind != System.Text.Json.JsonValueKind.Null);

        // a freelancer cannot call admin endpoints; the admin queue is admin only
        Assert.Equal(HttpStatusCode.Forbidden, (await fl.GetAsync("/api/v1/admin/queue")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/queue")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/freelancer/offers")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/v1/services")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/projects/{Guid.NewGuid()}/history")).StatusCode);
        _ = project;
    }

    [Fact]
    public async Task Draft_project_history_is_an_empty_list_and_hidden_projects_stay_404()
    {
        var (client, _) = await UserAsync("CLIENT");
        var (other, _) = await UserAsync("CLIENT");
        var (admin, _) = await UserAsync("ADMIN");
        var body = new
        {
            title = "Villa",
            propertyTypeId = await LookupIdAsync(client, "property-types"),
            cityId = await LookupIdAsync(client, "cities"),
            totalAreaM2 = 250,
            requirements = "Modern living room",
        };
        var p = (await J(await client.PostAsJsonAsync("/api/v1/projects", body))).GetProperty("id").GetString()!;
        var ok = await client.GetAsync($"/api/v1/projects/{p}/history");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(0, (await J(ok)).GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/projects/{p}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/projects/{p}/history")).StatusCode);
    }

    [Fact]
    public async Task Client_cancels_before_work_and_a_design_with_waiting_implementation_needs_a_choice()
    {
        var (client, _) = await UserAsync("CLIENT");
        var (admin, _) = await UserAsync("ADMIN");
        var body = new
        {
            title = "Villa",
            propertyTypeId = await LookupIdAsync(client, "property-types"),
            cityId = await LookupIdAsync(client, "cities"),
            totalAreaM2 = 250,
            requirements = "Modern living room",
        };
        var p = (await J(await client.PostAsJsonAsync("/api/v1/projects", body))).GetProperty("id").GetString()!;
        var design = (await J(await client.PostAsJsonAsync($"/api/v1/projects/{p}/services", new { catalogServiceId = await CatalogIdAsync(client, "D-01") }))).GetProperty("id").GetString()!;
        var impl = (await J(await client.PostAsJsonAsync($"/api/v1/projects/{p}/services", new { catalogServiceId = await CatalogIdAsync(client, "I-02"), linkedDesignServiceId = design }))).GetProperty("id").GetString()!;
        await client.PostAsync($"/api/v1/projects/{p}/submit", null);

        Assert.Equal(HttpStatusCode.BadRequest, (await Act(client, design, "cancel", new { reason = Reason })).StatusCode);   // linkedAction required (BR-19)
        Assert.Equal(HttpStatusCode.BadRequest, (await Act(client, design, "cancel", new { reason = Reason, linkedAction = "unlink" })).StatusCode);   // admin only
        Assert.Equal("CANCELLED", (await J(await Act(client, design, "cancel", new { reason = Reason, linkedAction = "cancel" }))).GetProperty("status").GetString());
        Assert.Equal("CANCELLED", (await J(await client.GetAsync($"/api/v1/services/{impl}"))).GetProperty("status").GetString());
        Assert.Equal("CANCELLED", (await J(await client.GetAsync($"/api/v1/projects/{p}"))).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(admin, impl, "accept")).StatusCode);

        // admin unlink path
        var (project2, d2) = await SubmittedAsync(client, "D-03");
        var impl2 = (await J(await client.PostAsJsonAsync($"/api/v1/projects/{project2}/services", new { catalogServiceId = await CatalogIdAsync(client, "I-03"), linkedDesignServiceId = d2 }))).GetProperty("id").GetString()!;
        Assert.Equal("SUBMITTED", (await J(await Act(admin, d2, "cancel", new { reason = Reason, linkedAction = "unlink" }))).GetProperty("status").GetString() is "CANCELLED" ? "SUBMITTED" : "x");
        Assert.Equal("SUBMITTED", (await J(await client.GetAsync($"/api/v1/services/{impl2}"))).GetProperty("status").GetString());
    }
}
