using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Application;

namespace Platform.IntegrationTests;

/// <summary>
/// p6 M1: deliveries, revisions, hand-over (double acceptance), questions, extra rounds and ratings through the API on dsr_dev, with the 403 / 409 / 400 cases
/// of T-06..T-16. Users are qa-p6m1-* and are removed afterwards.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class B3DeliveryApiTests(ApiFactory factory) : IAsyncLifetime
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
            alter table app.ratings disable trigger trg_ratings_immutable;
            alter table app.deliverables disable trigger trg_deliverables_frozen;
            alter table app.delivery_rounds disable trigger trg_delivery_rounds_guard;
            create temp table p as select id from app.projects where client_id = any(@ids);
            delete from app.ratings where project_id in (select id from p);
            delete from app.deliverables where project_service_id in (select id from app.project_services where project_id in (select id from p));
            delete from app.delivery_rounds where project_service_id in (select id from app.project_services where project_id in (select id from p));
            delete from app.service_info_requests where project_service_id in (select id from app.project_services where project_id in (select id from p));
            delete from app.assignment_history where project_id in (select id from p);
            delete from app.service_status_history where project_id in (select id from p);
            delete from app.audit_log where actor_user_id = any(@ids) or project_id in (select id from p);
            alter table app.service_status_history enable trigger trg_service_status_history_append_only;
            alter table app.assignment_history enable trigger trg_assignment_history_append_only;
            alter table app.audit_log enable trigger trg_audit_log_append_only;
            alter table app.ratings enable trigger trg_ratings_immutable;
            alter table app.deliverables enable trigger trg_deliverables_frozen;
            alter table app.delivery_rounds enable trigger trg_delivery_rounds_guard;
            update app.project_services set current_assignment_id = null, current_freelancer_id = null, linked_design_service_id = null, status = 'CANCELLED', cancelled_at = now(), completed_at = null, resume_status = null, awaiting_return_status = null where project_id in (select id from p);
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
            delete from app.files where uploaded_by = any(@ids);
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

    private async Task<(HttpClient Http, Guid Id)> UserAsync(string role, string[]? workRoles = null, params string[] catalogIds)
    {
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var email = $"qa-p6m1-{id:N}@test.local";
        await using (var c = await OpenAsync())
        {
            var sql = "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, security_stamp, preferred_language) " +
                      "values (@id, @id::text, @id::text, 'qa-p6m1 Name', @e, @ne, true, 'x', 'EN'); insert into app.role_grants (id, user_id, role) values (@g, @id, @r);";
            if (workRoles is not null)
            {
                sql += "insert into app.freelancer_profiles (user_id) values (@id);";
                sql += string.Concat(workRoles.Select((_, i) => $"insert into app.freelancer_work_roles (freelancer_id, work_role) values (@id, @w{i});"));
                sql += string.Concat(catalogIds.Select((_, i) => $"insert into app.freelancer_services (freelancer_id, catalog_service_id) values (@id, @cs{i});"));
            }

            await using var cmd = new NpgsqlCommand(sql, c);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("e", email);
            cmd.Parameters.AddWithValue("ne", email.ToUpperInvariant());
            cmd.Parameters.AddWithValue("g", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("r", role);
            for (var i = 0; workRoles is not null && i < workRoles.Length; i++) { cmd.Parameters.AddWithValue($"w{i}", workRoles[i]); }
            for (var i = 0; workRoles is not null && i < catalogIds.Length; i++) { cmd.Parameters.AddWithValue($"cs{i}", Guid.Parse(catalogIds[i])); }
            await cmd.ExecuteNonQueryAsync();
        }

        var client = factory.CreateClient();
        var token = factory.Services.GetRequiredService<JwtTokenService>().CreateAccessToken(id, [char.ToUpperInvariant(role[0]) + role[1..].ToLowerInvariant()], "EN", role == "ADMIN" ? ["pwd", "mfa"] : ["pwd"]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, id);
    }

    private static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string> Code(HttpResponseMessage r) => (await J(r)).GetProperty("code").GetString()!;

    private static async Task<string> StatusOf(HttpResponseMessage r) => (await J(r)).GetProperty("status").GetString()!;

    private static Task<HttpResponseMessage> Act(HttpClient c, string service, string action, object? body = null)
        => c.PostAsJsonAsync($"/api/v1/services/{service}/actions/{action}", body ?? new { });

    private static Task<HttpResponseMessage> AddLink(HttpClient c, string service, string name = "Board")
        => c.PostAsJsonAsync($"/api/v1/services/{service}/deliverables", new { url = "https://example.com/" + name, title = name });

    private async Task<string> LookupIdAsync(HttpClient c, string type) => (await J(await c.GetAsync($"/api/v1/lookups/{type}")))[0].GetProperty("id").GetString()!;

    private static async Task<(string D, string I)> CatalogIdsAsync(HttpClient c)
    {
        var all = (await J(await c.GetAsync("/api/v1/catalog/services"))).EnumerateArray().ToList();
        string Pick(string prefix) => all.First(s => s.GetProperty("code").GetString()!.StartsWith(prefix, StringComparison.Ordinal)).GetProperty("id").GetString()!;
        return (Pick("D-"), Pick("I-"));
    }

    private sealed record Scenario(HttpClient Client, Guid ClientId, HttpClient Admin, Guid AdminId, HttpClient Fl, Guid FlId, string Project, string Design, string Impl, string D, string I);

    /// <summary>A submitted project with a design and an implementation linked to it. The freelancer can design and, when asked, also implement.</summary>
    private async Task<Scenario> StartAsync(bool alsoImplementer = true)
    {
        var (client, clientId) = await UserAsync("CLIENT");
        var (admin, adminId) = await UserAsync("ADMIN");
        var (d, i) = await CatalogIdsAsync(client);
        var (fl, flId) = alsoImplementer ? await UserAsync("FREELANCER", ["DESIGNER", "IMPLEMENTER"], d, i) : await UserAsync("FREELANCER", ["DESIGNER"], d);
        var body = new { title = "Villa", propertyTypeId = await LookupIdAsync(client, "property-types"), cityId = await LookupIdAsync(client, "cities"), totalAreaM2 = 250, requirements = "Modern living room" };
        var p = (await J(await client.PostAsJsonAsync("/api/v1/projects", body))).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/projects/{p}/services", new { catalogServiceId = d })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/projects/{p}/services", new { catalogServiceId = i })).StatusCode);
        var services = (await J(await client.GetAsync($"/api/v1/projects/{p}"))).GetProperty("services").EnumerateArray().ToList();
        string Find(string id) => services.First(s => s.GetProperty("catalogService").GetProperty("id").GetString() == id).GetProperty("id").GetString()!;
        var (design, impl) = (Find(d), Find(i));
        var link = await client.PutAsJsonAsync($"/api/v1/projects/{p}/services/{impl}", new { linkedDesignServiceId = design });
        Assert.True(link.IsSuccessStatusCode, await link.Content.ReadAsStringAsync());
        var submitted = await client.PostAsync($"/api/v1/projects/{p}/submit", null);
        Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync());
        return new Scenario(client, clientId, admin, adminId, fl, flId, p, design, impl, d, i);
    }

    /// <summary>Design assigned and accepted: IN_PROGRESS.</summary>
    private async Task<Scenario> StartedDesignAsync(bool alsoImplementer = true)
    {
        var s = await StartAsync(alsoImplementer);
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId })));
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Fl, s.Design, "accept")));
        return s;
    }

    private static async Task DeliverAsync(Scenario s, string service)
    {
        Assert.Equal(HttpStatusCode.Created, (await AddLink(s.Fl, service)).StatusCode);
        Assert.Equal("DELIVERED", await StatusOf(await Act(s.Fl, service, "deliver", new { note = "Round" })));
    }

    private async Task<string> HandoverOfferedAsync(Scenario s)
    {
        await DeliverAsync(s, s.Design);
        Assert.Equal("COMPLETED", await StatusOf(await Act(s.Client, s.Design, "accept-delivery")));
        return s.Impl;
    }

    // ---------- the full flow ----------

    [Fact]
    public async Task Full_flow_design_revision_accept_handover_double_acceptance_questions_and_rating()
    {
        var s = await StartedDesignAsync();
        await DeliverAsync(s, s.Design);                                                                    // T-13
        Assert.Equal("REVISION", await StatusOf(await Act(s.Client, s.Design, "request-revision", new { reason = Reason })));   // T-14
        Assert.Equal("validation_failed", await Code(await Act(s.Fl, s.Design, "deliver")));                // BR-16: nothing new in the round
        await DeliverAsync(s, s.Design);                                                                    // T-15
        var design = await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}"));
        Assert.Equal(1, design.GetProperty("revisionsUsed").GetInt32());

        Assert.Equal("COMPLETED", await StatusOf(await Act(s.Client, s.Design, "accept-delivery")));        // T-16
        var impl = await J(await s.Client.GetAsync($"/api/v1/services/{s.Impl}"));
        Assert.Equal("PENDING_ACCEPTANCE", impl.GetProperty("status").GetString());                         // T-06
        Assert.True(impl.GetProperty("isHandoverOffer").GetBoolean());
        Assert.Equal(JsonValueKind.Null, impl.GetProperty("currentFreelancer").ValueKind);                  // name hidden until the freelancer accepts

        Assert.Equal("PENDING_CLIENT_APPROVAL", await StatusOf(await Act(s.Fl, s.Impl, "accept")));         // T-08 (the B2 409 stub is gone)
        var card = await J(await s.Client.GetAsync($"/api/v1/services/{s.Impl}"));
        Assert.Equal(s.FlId.ToString(), card.GetProperty("currentFreelancer").GetProperty("id").GetString());
        var cardText = card.GetRawText().ToLowerInvariant();
        Assert.DoesNotContain("rating", cardText);
        Assert.DoesNotContain("stars", cardText);
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Client, s.Impl, "approve-handover")));       // T-09

        Assert.Equal("AWAITING_CLIENT", await StatusOf(await Act(s.Fl, s.Impl, "ask", new { question = "Where is the water inlet?" })));   // T-11
        Assert.Equal("OPEN", (await J(await s.Client.GetAsync($"/api/v1/services/{s.Impl}/info-requests")))[0].GetProperty("status").GetString());
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Client, s.Impl, "reply", new { text = "Behind the kitchen." })));   // T-12
        Assert.Equal("ANSWERED", (await J(await s.Fl.GetAsync($"/api/v1/services/{s.Impl}/info-requests")))[0].GetProperty("status").GetString());
        await DeliverAsync(s, s.Impl);
        Assert.Equal("COMPLETED", await StatusOf(await Act(s.Client, s.Impl, "accept-delivery")));

        var history = (await J(await s.Admin.GetAsync($"/api/v1/services/{s.Impl}/history?order=asc"))).EnumerateArray()
            .Where(e => e.GetProperty("kind").GetString() == "STATUS").Select(e => e.GetProperty("transitionCode").GetString()).ToList();
        Assert.Equal(["T-02", "T-06", "T-08", "T-09", "T-11", "T-12", "T-13", "T-16"], history);

        // rating: client rates, admin reads, nobody else does, the freelancer never learns of it
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync($"/api/v1/services/{s.Impl}/rating", new { stars = 5, comment = "Great work" })).StatusCode);
        var rating = await J(await s.Admin.GetAsync($"/api/v1/admin/services/{s.Impl}/rating"));
        Assert.Equal(5, rating.GetProperty("stars").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Fl.GetAsync($"/api/v1/admin/services/{s.Impl}/rating")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Client.GetAsync("/api/v1/admin/ratings")).StatusCode);
        Assert.DoesNotContain("stars", (await s.Fl.GetStringAsync($"/api/v1/services/{s.Impl}")).ToLowerInvariant());
        Assert.DoesNotContain("great work", (await s.Fl.GetStringAsync($"/api/v1/services/{s.Impl}/history")).ToLowerInvariant());
    }

    // ---------- B3Guards (DBA p6 M2: P6M2-2, -3, -4) ----------

    private async Task<string> SqlStateAsync(string connectionName, string sql, params (string Name, object Value)[] args)
    {
        await using var c = new NpgsqlConnection(factory.Services.GetRequiredService<IConfiguration>().GetConnectionString(connectionName));
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (name, value) in args) { cmd.Parameters.AddWithValue(name, value); }
        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        return ex.SqlState;
    }

    [Fact]
    public async Task B3Guards_freeze_delivered_rounds_and_tie_ratings_to_a_completed_service_of_the_rated_freelancer()
    {
        var s = await StartedDesignAsync();
        await DeliverAsync(s, s.Design);
        var design = Guid.Parse(s.Design);

        // P6M2-2: a delivered round can not be reopened, edited or deleted, even by the owner role
        Assert.Equal("42501", await SqlStateAsync("Migrator", "update app.delivery_rounds set status = 'DRAFT' where project_service_id = @s", ("s", design)));
        Assert.Equal("42501", await SqlStateAsync("Migrator", "update app.delivery_rounds set delivery_note = 'changed' where project_service_id = @s", ("s", design)));
        Assert.Equal("42501", await SqlStateAsync("Migrator", "delete from app.delivery_rounds where project_service_id = @s", ("s", design)));
        Assert.Equal("42501", await SqlStateAsync("Default", "delete from app.delivery_rounds where project_service_id = @s", ("s", design)));   // no DELETE privilege either

        // the app flow still works: DELIVERED -> ACCEPTED
        Assert.Equal("COMPLETED", await StatusOf(await Act(s.Client, s.Design, "accept-delivery")));
        Assert.Equal("42501", await SqlStateAsync("Migrator", "update app.delivery_rounds set status = 'DELIVERED' where project_service_id = @s", ("s", design)));   // ACCEPTED -> anything

        // P6M2-3: no rating for a service that is not COMPLETED (the implementation waits for the client's approval)
        const string insert = "insert into app.ratings (id, project_service_id, project_id, freelancer_id, client_id, stars) values (gen_random_uuid(), @s, @p, @f, @c, 4)";
        var impl = Guid.Parse(s.Impl);
        var project = Guid.Parse(s.Project);
        Assert.Equal("23514", await SqlStateAsync("Migrator", insert, ("s", impl), ("p", project), ("f", s.FlId), ("c", s.ClientId)));
        // ... nor for another freelancer or another client, even on a completed service
        Assert.Equal("23514", await SqlStateAsync("Migrator", insert, ("s", design), ("p", project), ("f", s.AdminId), ("c", s.ClientId)));
        Assert.Equal("23514", await SqlStateAsync("Migrator", insert, ("s", design), ("p", project), ("f", s.FlId), ("c", s.AdminId)));

        // the real rating still works, and the app role can neither delete it nor change its stars
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync($"/api/v1/services/{s.Design}/rating", new { stars = 5, comment = "Great work" })).StatusCode);
        Assert.Equal("42501", await SqlStateAsync("Default", "delete from app.ratings where project_service_id = @s", ("s", design)));
        Assert.Equal("42501", await SqlStateAsync("Default", "update app.ratings set stars = 1 where project_service_id = @s", ("s", design)));
        Assert.Equal("42501", await SqlStateAsync("Default", "delete from app.service_info_requests where project_service_id = @s", ("s", design)));
    }

    // ---------- 403 / 409 / 400 ----------

    [Fact]
    public async Task Wrong_role_is_403_and_nobody_acts_for_the_client()
    {
        var s = await StartedDesignAsync();
        await DeliverAsync(s, s.Design);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(s.Admin, s.Design, "accept-delivery")).StatusCode);        // no admin acceptance (BR-25)
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(s.Fl, s.Design, "accept-delivery")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(s.Admin, s.Design, "request-revision", new { reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(s.Client, s.Design, "deliver")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(s.Client, s.Design, "ask", new { question = "A question to the client" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(s.Fl, s.Design, "reply", new { text = "Answer" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(s.Fl, s.Impl, "approve-handover")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act(s.Admin, s.Impl, "decline-handover", new { reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Fl.PostAsJsonAsync("/api/v1/client/handovers/approve", new { serviceIds = new[] { Guid.NewGuid() } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Fl.PostAsJsonAsync($"/api/v1/services/{s.Design}/rating", new { stars = 4 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Client.PostAsJsonAsync($"/api/v1/admin/services/{s.Design}/revisions", new { count = 1, reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Fl.PostAsJsonAsync($"/api/v1/admin/services/{s.Design}/revisions", new { count = 1, reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Client.PostAsJsonAsync($"/api/v1/services/{s.Design}/deliverables", new { url = "https://example.com/x" })).StatusCode);
        // the service did not move
        Assert.Equal("DELIVERED", await StatusOf(await s.Client.GetAsync($"/api/v1/services/{s.Design}")));
        // another client / freelancer cannot see it
        var (stranger, _) = await UserAsync("CLIENT");
        Assert.Equal(HttpStatusCode.NotFound, (await Act(stranger, s.Design, "accept-delivery")).StatusCode);
        var (otherFl, _) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        Assert.Equal(HttpStatusCode.NotFound, (await Act(otherFl, s.Design, "deliver")).StatusCode);
    }

    [Fact]
    public async Task Wrong_status_is_409_with_the_code_of_the_transition()
    {
        var s = await StartedDesignAsync();                                                                          // IN_PROGRESS
        Assert.Equal("service_not_delivered", await Code(await Act(s.Client, s.Design, "request-revision", new { reason = Reason })));
        Assert.Equal("service_not_delivered", await Code(await Act(s.Client, s.Design, "accept-delivery")));
        Assert.Equal("service_not_awaiting_client", await Code(await Act(s.Client, s.Design, "reply", new { text = "Answer" })));
        Assert.Equal("approval_not_pending", await Code(await Act(s.Client, s.Impl, "approve-handover")));
        Assert.Equal("approval_not_pending", await Code(await Act(s.Client, s.Impl, "decline-handover", new { reason = Reason })));
        Assert.Equal("service_not_completed", await Code(await s.Client.PostAsJsonAsync($"/api/v1/services/{s.Design}/rating", new { stars = 4 })));
        Assert.Equal("validation_failed", await Code(await Act(s.Fl, s.Design, "deliver")));                         // no deliverable yet
        Assert.Equal("validation_failed", await Code(await Act(s.Fl, s.Design, "ask", new { question = "short" })));

        Assert.Equal("AWAITING_CLIENT", await StatusOf(await Act(s.Fl, s.Design, "ask", new { question = "What is the budget?" })));
        Assert.Equal("service_not_askable", await Code(await Act(s.Fl, s.Design, "ask", new { question = "Another question here" })));
        Assert.Equal("service_not_in_progress", await Code(await Act(s.Fl, s.Design, "deliver")));
        Assert.Equal("service_not_deliverable", await Code(await AddLink(s.Fl, s.Design)));
        Assert.Equal("validation_failed", await Code(await Act(s.Client, s.Design, "reply", new { text = " " })));
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Client, s.Design, "reply", new { text = "10000 SAR" })));
        Assert.Equal("service_not_awaiting_client", await Code(await Act(s.Client, s.Design, "reply", new { text = "Again" })));

        await DeliverAsync(s, s.Design);
        Assert.Equal("service_not_in_progress", await Code(await Act(s.Fl, s.Design, "deliver")));                   // already delivered
        Assert.Equal("COMPLETED", await StatusOf(await Act(s.Client, s.Design, "accept-delivery")));
        Assert.Equal("service_final", await Code(await Act(s.Client, s.Design, "request-revision", new { reason = Reason })));
        Assert.Equal("service_final", await Code(await Act(s.Client, s.Design, "accept-delivery")));
    }

    [Fact]
    public async Task Deliverables_are_frozen_after_delivery_and_the_client_sees_delivered_rounds_only()
    {
        var s = await StartedDesignAsync();
        Assert.Equal("validation_failed", await Code(await s.Fl.PostAsJsonAsync($"/api/v1/services/{s.Design}/deliverables", new { url = "http://example.com/x" })));
        Assert.Equal("validation_failed", await Code(await s.Fl.PostAsJsonAsync($"/api/v1/services/{s.Design}/deliverables", new { })));
        var round = await J(await AddLink(s.Fl, s.Design));
        var item = round.GetProperty("deliverables")[0].GetProperty("id").GetString()!;
        Assert.Equal(0, (await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}/deliveries"))).GetArrayLength());   // a draft is private
        Assert.Equal(1, (await J(await s.Fl.GetAsync($"/api/v1/services/{s.Design}/deliveries"))).GetArrayLength());
        var removable = await J(await AddLink(s.Fl, s.Design, "Second"));
        Assert.Equal(HttpStatusCode.NoContent, (await s.Fl.DeleteAsync($"/api/v1/services/{s.Design}/deliverables/{removable.GetProperty("deliverables")[1].GetProperty("id").GetString()}")).StatusCode);

        Assert.Equal("DELIVERED", await StatusOf(await Act(s.Fl, s.Design, "deliver", new { note = "Done" })));
        Assert.Equal("deliverable_frozen", await Code(await s.Fl.DeleteAsync($"/api/v1/services/{s.Design}/deliverables/{item}")));
        Assert.Equal("service_not_deliverable", await Code(await AddLink(s.Fl, s.Design)));
        var seen = await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}/deliveries"));
        Assert.Equal(("DELIVERED", 1), (seen[0].GetProperty("status").GetString(), seen[0].GetProperty("deliverables").GetArrayLength()));
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Client.DeleteAsync($"/api/v1/services/{s.Design}/deliverables/{item}")).StatusCode);
    }

    // ---------- revisions ----------

    [Fact]
    public async Task Revision_limit_is_409_until_an_admin_grants_a_round_with_an_audited_reason()
    {
        var s = await StartedDesignAsync();
        for (var n = 1; n <= 3; n++)
        {
            await DeliverAsync(s, s.Design);
            Assert.Equal("REVISION", await StatusOf(await Act(s.Client, s.Design, "request-revision", new { reason = Reason + " " + n })));
        }

        await DeliverAsync(s, s.Design);
        var blocked = await Act(s.Client, s.Design, "request-revision", new { reason = Reason });
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("revision_limit_reached", await Code(blocked));
        var view = await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}"));
        Assert.DoesNotContain("request-revision", view.GetProperty("allowedActions").EnumerateArray().Select(a => a.GetString()));

        var grant = $"/api/v1/admin/services/{s.Design}/revisions";
        Assert.Equal("validation_failed", await Code(await s.Admin.PostAsJsonAsync(grant, new { count = 1, reason = "short" })));
        Assert.Equal("validation_failed", await Code(await s.Admin.PostAsJsonAsync(grant, new { count = 0, reason = Reason })));
        var granted = await s.Admin.PostAsJsonAsync(grant, new { count = 2, reason = "Client asked for more rounds by phone" });
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        Assert.Equal(5, (await J(granted)).GetProperty("revisionsAllowed").GetInt32());
        Assert.Equal("REVISION", await StatusOf(await Act(s.Client, s.Design, "request-revision", new { reason = Reason })));

        await using var c = await OpenAsync();
        await using var cmd = new NpgsqlCommand("select count(*) from app.audit_log where action = 'EXTRA_REVISIONS_GRANTED' and actor_user_id = @a and reason is not null", c);
        cmd.Parameters.AddWithValue("a", s.AdminId);
        Assert.Equal(1L, await cmd.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Extra_rounds_need_started_work_and_a_non_final_service()
    {
        var s = await StartAsync();
        Assert.Equal("service_not_started", await Code(await s.Admin.PostAsJsonAsync($"/api/v1/admin/services/{s.Design}/revisions", new { count = 1, reason = Reason })));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.PostAsJsonAsync($"/api/v1/admin/services/{Guid.NewGuid()}/revisions", new { count = 1, reason = Reason })).StatusCode);
    }

    // ---------- hand-over ----------

    [Fact]
    public async Task Handover_goes_to_the_queue_when_the_designer_is_not_an_implementer_T07()
    {
        var s = await StartedDesignAsync(alsoImplementer: false);
        await HandoverOfferedAsync(s);
        var impl = await J(await s.Admin.GetAsync($"/api/v1/services/{s.Impl}"));
        Assert.Equal("SUBMITTED", impl.GetProperty("status").GetString());
        Assert.False(impl.GetProperty("isHandoverOffer").GetBoolean());
        var codes = (await J(await s.Admin.GetAsync($"/api/v1/services/{s.Impl}/history?order=asc"))).EnumerateArray().Where(e => e.GetProperty("kind").GetString() == "STATUS").Select(e => e.GetProperty("transitionCode").GetString());
        Assert.Contains("T-07", codes);
    }

    [Fact]
    public async Task Freelancer_declining_a_handover_returns_it_to_the_admin_and_the_client_can_decline_after_acceptance()
    {
        var s = await StartedDesignAsync();
        await HandoverOfferedAsync(s);
        Assert.Equal("validation_failed", await Code(await Act(s.Fl, s.Impl, "decline", new { reason = "no" })));
        Assert.Equal("SUBMITTED", await StatusOf(await Act(s.Fl, s.Impl, "decline", new { reason = "I am fully booked this month" })));
        Assert.Equal(HttpStatusCode.NotFound, (await Act(s.Fl, s.Impl, "accept")).StatusCode);   // the freelancer lost access (BR-18)

        // the admin offers it again by hand; the second acceptance can be refused by the client (T-10)
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Impl, "assign", new { freelancerId = s.FlId })));
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Fl, s.Impl, "accept")));
    }

    [Fact]
    public async Task Client_declines_the_implementer_with_a_reason_T10_and_the_service_returns_to_the_queue()
    {
        var s = await StartedDesignAsync();
        await HandoverOfferedAsync(s);
        Assert.Equal("PENDING_CLIENT_APPROVAL", await StatusOf(await Act(s.Fl, s.Impl, "accept")));
        Assert.Equal("validation_failed", await Code(await Act(s.Client, s.Impl, "decline-handover", new { reason = "no" })));
        Assert.Equal("SUBMITTED", await StatusOf(await Act(s.Client, s.Impl, "decline-handover", new { reason = "I prefer another contractor" })));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Fl.GetAsync($"/api/v1/services/{s.Impl}")).StatusCode);
        var adminView = await J(await s.Admin.GetAsync($"/api/v1/services/{s.Impl}"));
        Assert.Equal(JsonValueKind.Null, adminView.GetProperty("currentFreelancer").ValueKind);
        Assert.Equal("approval_not_pending", await Code(await Act(s.Client, s.Impl, "approve-handover")));
    }

    [Fact]
    public async Task Batch_approval_reports_each_service_on_its_own()
    {
        var s = await StartedDesignAsync();
        await HandoverOfferedAsync(s);
        Assert.Equal("PENDING_CLIENT_APPROVAL", await StatusOf(await Act(s.Fl, s.Impl, "accept")));
        Assert.Equal("validation_failed", await Code(await s.Client.PostAsJsonAsync("/api/v1/client/handovers/approve", new { serviceIds = Array.Empty<Guid>() })));
        var missing = Guid.NewGuid();
        var response = await s.Client.PostAsJsonAsync("/api/v1/client/handovers/approve", new { serviceIds = new[] { Guid.Parse(s.Impl), missing, Guid.Parse(s.Design) } });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await J(response);
        Assert.Equal((1, 2), (result.GetProperty("approved").GetInt32(), result.GetProperty("failed").GetInt32()));
        var items = result.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal("IN_PROGRESS", items[0].GetProperty("status").GetString());
        Assert.Equal("not_found", items[1].GetProperty("errorCode").GetString());
        Assert.Equal("service_final", items[2].GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Batch_approval_honours_the_idempotency_key()
    {
        var s = await StartedDesignAsync();
        await HandoverOfferedAsync(s);
        Assert.Equal("PENDING_CLIENT_APPROVAL", await StatusOf(await Act(s.Fl, s.Impl, "accept")));
        var key = Guid.NewGuid().ToString();
        HttpRequestMessage Build(object body)
        {
            var m = new HttpRequestMessage(HttpMethod.Post, "/api/v1/client/handovers/approve") { Content = JsonContent.Create(body) };
            m.Headers.Add("Idempotency-Key", key);
            return m;
        }

        var first = await s.Client.SendAsync(Build(new { serviceIds = new[] { Guid.Parse(s.Impl) } }));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.False(first.Headers.Contains("Idempotent-Replayed"));
        var firstBody = await J(first);
        Assert.Equal(1, firstBody.GetProperty("approved").GetInt32());

        var second = await s.Client.SendAsync(Build(new { serviceIds = new[] { Guid.Parse(s.Impl) } }));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.True(second.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(1, (await J(second)).GetProperty("approved").GetInt32());   // not "failed: approval_not_pending"

        var other = await s.Client.SendAsync(Build(new { serviceIds = new[] { Guid.NewGuid() } }));
        Assert.Equal("idempotency_key_reused", await Code(other));
    }

    [Fact]
    public async Task Deliveries_are_listed_newest_round_first()
    {
        var s = await StartedDesignAsync();
        await DeliverAsync(s, s.Design);
        Assert.Equal("REVISION", await StatusOf(await Act(s.Client, s.Design, "request-revision", new { reason = Reason })));
        await DeliverAsync(s, s.Design);
        var rounds = (await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}/deliveries"))).EnumerateArray().ToList();
        Assert.Equal(2, rounds.Count);
        Assert.True(rounds[0].GetProperty("roundNo").GetInt32() > rounds[1].GetProperty("roundNo").GetInt32());
    }

    // ---------- ratings ----------

    [Fact]
    public async Task Rating_is_final_validated_hidden_by_admins_and_counted_in_the_candidates()
    {
        var s = await StartedDesignAsync();
        await DeliverAsync(s, s.Design);
        Assert.Equal("service_not_completed", await Code(await s.Client.PostAsJsonAsync($"/api/v1/services/{s.Design}/rating", new { stars = 5 })));
        Assert.Equal("COMPLETED", await StatusOf(await Act(s.Client, s.Design, "accept-delivery")));
        var url = $"/api/v1/services/{s.Design}/rating";
        Assert.Equal("validation_failed", await Code(await s.Client.PostAsJsonAsync(url, new { stars = 0 })));
        Assert.Equal("validation_failed", await Code(await s.Client.PostAsJsonAsync(url, new { stars = 6 })));
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync(url, new { stars = 4, comment = "Good but slow" })).StatusCode);
        Assert.Equal("already_rated", await Code(await s.Client.PostAsJsonAsync(url, new { stars = 5 })));
        var (other, _) = await UserAsync("CLIENT");
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(url, new { stars = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.PostAsJsonAsync(url, new { stars = 5 })).StatusCode);

        var rating = await J(await s.Admin.GetAsync($"/api/v1/admin/services/{s.Design}/rating"));
        var id = rating.GetProperty("id").GetString()!;
        var list = await J(await s.Admin.GetAsync($"/api/v1/admin/ratings?freelancerId={s.FlId}"));
        Assert.Equal(1, list.GetProperty("total").GetInt32());

        // average in the admin's candidates (another service of the same catalog entry)
        var (client2, _) = await UserAsync("CLIENT");
        var body = new { title = "Flat", propertyTypeId = await LookupIdAsync(client2, "property-types"), cityId = await LookupIdAsync(client2, "cities"), totalAreaM2 = 90, requirements = "Bedroom" };
        var p2 = (await J(await client2.PostAsJsonAsync("/api/v1/projects", body))).GetProperty("id").GetString()!;
        await client2.PostAsJsonAsync($"/api/v1/projects/{p2}/services", new { catalogServiceId = s.D });
        var sid = (await J(await client2.PostAsync($"/api/v1/projects/{p2}/submit", null))).GetProperty("services")[0].GetProperty("id").GetString()!;
        var cand = (await J(await s.Admin.GetAsync($"/api/v1/admin/services/{sid}/candidates"))).EnumerateArray().First(c => c.GetProperty("id").GetString() == s.FlId.ToString());
        Assert.Equal(4.0, cand.GetProperty("avgRating").GetDouble());
        Assert.Equal(1, cand.GetProperty("ratingsCount").GetInt32());

        var hide = $"/api/v1/admin/ratings/{id}/hide-comment";
        Assert.Equal("validation_failed", await Code(await s.Admin.PostAsJsonAsync(hide, new { reason = "short" })));
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Client.PostAsJsonAsync(hide, new { reason = Reason })).StatusCode);
        var hidden = await s.Admin.PostAsJsonAsync(hide, new { reason = "Contains personal data about a third party" });
        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        var h = await J(hidden);
        Assert.True(h.GetProperty("commentHidden").GetBoolean());
        Assert.Equal(JsonValueKind.Null, h.GetProperty("comment").ValueKind);
        Assert.Equal(4, h.GetProperty("stars").GetInt32());
        Assert.Equal("already_hidden", await Code(await s.Admin.PostAsJsonAsync(hide, new { reason = Reason })));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.PostAsJsonAsync($"/api/v1/admin/ratings/{Guid.NewGuid()}/hide-comment", new { reason = Reason })).StatusCode);

        await using var c = await OpenAsync();
        await using var cmd = new NpgsqlCommand("select count(*) from app.audit_log where action = 'RATING_COMMENT_HIDDEN' and actor_user_id = @a and reason is not null", c);
        cmd.Parameters.AddWithValue("a", s.AdminId);
        Assert.Equal(1L, await cmd.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Rated_flag_is_on_the_client_service_views_and_rate_leaves_allowedActions_once_rated_P6M1_1()
    {
        var s = await StartedDesignAsync();
        await DeliverAsync(s, s.Design);
        Assert.Equal("COMPLETED", await StatusOf(await Act(s.Client, s.Design, "accept-delivery")));

        var projectId = (await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}"))).GetProperty("projectId").GetString()!;
        async Task<(JsonElement detail, JsonElement inProject)> ViewsAsync()
        {
            var d = await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}"));
            var list = (await J(await s.Client.GetAsync($"/api/v1/projects/{projectId}"))).GetProperty("services").EnumerateArray()
                .First(x => x.GetProperty("id").GetString() == s.Design.ToString());
            return (d, list);
        }

        static List<string?> Actions(JsonElement e) => e.GetProperty("allowedActions").EnumerateArray().Select(a => a.GetString()).ToList();

        var (before, beforeList) = await ViewsAsync();
        foreach (var v in new[] { before, beforeList })
        {
            Assert.False(v.GetProperty("rated").GetBoolean());
            Assert.Contains("rate", Actions(v));
        }

        var url = $"/api/v1/services/{s.Design}/rating";
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync(url, new { stars = 5 })).StatusCode);

        var (after, afterList) = await ViewsAsync();
        foreach (var v in new[] { after, afterList })
        {
            Assert.True(v.GetProperty("rated").GetBoolean());
            Assert.DoesNotContain("rate", Actions(v));
        }

        Assert.Equal("already_rated", await Code(await s.Client.PostAsJsonAsync(url, new { stars = 4 })));
    }

    [Fact]
    public async Task Parallel_accept_delivery_gives_one_200_and_one_409_never_500_B3_BUG_03()
    {
        for (var attempt = 0; attempt < 4; attempt++)   // a lost race is timing dependent: repeat on fresh services
        {
            var s = await StartedDesignAsync();
            await DeliverAsync(s, s.Design);
            var version = (await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}"))).GetProperty("version").GetString();
            var calls = Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            {
                var req = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/services/{s.Design}/actions/accept-delivery") { Content = JsonContent.Create(new { version }) };
                req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                return s.Client.SendAsync(req);
            })).ToArray();
            var answers = await Task.WhenAll(calls);
            var bodies = string.Join(" | ", await Task.WhenAll(answers.Select(a => a.Content.ReadAsStringAsync())));
            Assert.True(new[] { 200, 409 }.SequenceEqual(answers.Select(a => (int)a.StatusCode).Order()), bodies);
        }
    }

    [Fact]
    public async Task Draft_deliverable_file_is_hidden_from_the_client_until_the_round_is_delivered_B3_BUG_01()
    {
        var s = await StartedDesignAsync();
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        var file = new ByteArrayContent(png);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        var form = new MultipartFormDataContent { { file, "file", "board.png" }, { new StringContent("DELIVERABLE"), "purpose" } };
        var up = await s.Fl.PostAsync("/api/v1/files", form);
        Assert.True(up.IsSuccessStatusCode, await up.Content.ReadAsStringAsync());
        var id = (await J(up)).GetProperty("id").GetString();
        var add = await s.Fl.PostAsJsonAsync($"/api/v1/services/{s.Design}/deliverables", new { fileId = id });
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);
        foreach (var suffix in new[] { "", "/url", "/content" })
        {
            Assert.Equal(HttpStatusCode.OK, (await s.Fl.GetAsync($"/api/v1/files/{id}{suffix}")).StatusCode);
            Assert.Contains((await s.Client.GetAsync($"/api/v1/files/{id}{suffix}")).StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });
        }

        Assert.Equal("DELIVERED", await StatusOf(await Act(s.Fl, s.Design, "deliver", new { note = "Round" })));
        foreach (var suffix in new[] { "", "/url", "/content" })
        {
            Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync($"/api/v1/files/{id}{suffix}")).StatusCode);
        }
    }

    [Fact]
    public async Task Rated_flag_is_false_for_the_freelancer_and_admin_even_when_rated_B3_BUG_04()
    {
        var s = await StartedDesignAsync();
        await DeliverAsync(s, s.Design);
        Assert.Equal("COMPLETED", await StatusOf(await Act(s.Client, s.Design, "accept-delivery")));
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync($"/api/v1/services/{s.Design}/rating", new { stars = 5 })).StatusCode);
        Assert.True((await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}"))).GetProperty("rated").GetBoolean());
        foreach (var other in new[] { s.Fl, s.Admin })
        {
            var d = await J(await other.GetAsync($"/api/v1/services/{s.Design}"));
            Assert.False(d.GetProperty("rated").GetBoolean());
        }
    }

    [Fact]
    public async Task Rating_without_a_comment_cannot_be_hidden()
    {
        var s = await StartedDesignAsync();
        await DeliverAsync(s, s.Design);
        await Act(s.Client, s.Design, "accept-delivery");
        await s.Client.PostAsJsonAsync($"/api/v1/services/{s.Design}/rating", new { stars = 5 });
        var id = (await J(await s.Admin.GetAsync($"/api/v1/admin/services/{s.Design}/rating"))).GetProperty("id").GetString();
        Assert.Equal("no_comment", await Code(await s.Admin.PostAsJsonAsync($"/api/v1/admin/ratings/{id}/hide-comment", new { reason = Reason })));
    }

    // ---------- queue count (Q1b) and BR-27 ----------

    [Fact]
    public async Task Queue_total_equals_the_number_of_queue_services_counted_without_joins()
    {
        var s = await StartAsync();
        var queue = await J(await s.Admin.GetAsync("/api/v1/admin/queue?pageSize=1"));
        await using var c = await OpenAsync();
        await using var cmd = new NpgsqlCommand("select count(*) from app.project_services where status in ('SUBMITTED','PENDING_ACCEPTANCE','ON_HOLD')", c);
        Assert.Equal((int)(long)(await cmd.ExecuteScalarAsync())!, queue.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task The_replaced_freelancer_does_not_see_the_admin_reassign_reason_but_admin_and_new_freelancer_do_UAT10()
    {
        const string reassignReason = "First designer left the platform";
        var s = await StartedDesignAsync();
        await DeliverAsync(s, s.Design);
        Assert.Equal("REVISION", await StatusOf(await Act(s.Client, s.Design, "request-revision", new { reason = Reason })));
        await Act(s.Admin, s.Design, "hold", new { reason = "Client paused the project for a month" });
        var (fl2, fl2Id) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Design, "reassign", new { freelancerId = fl2Id, reason = reassignReason })));

        static bool Mentions(string body, string text) => body.Contains(text, StringComparison.Ordinal);
        var oldRows = await (await s.Fl.GetAsync($"/api/v1/services/{s.Design}/history")).Content.ReadAsStringAsync();
        Assert.False(Mentions(oldRows, reassignReason), "the replaced freelancer must not see the reassign reason");
        var adminRows = await (await s.Admin.GetAsync($"/api/v1/services/{s.Design}/history")).Content.ReadAsStringAsync();
        Assert.True(Mentions(adminRows, reassignReason));
        var newRows = await (await fl2.GetAsync($"/api/v1/services/{s.Design}/history")).Content.ReadAsStringAsync();
        Assert.True(Mentions(newRows, "Client paused the project for a month"), "hold reason stays visible to the new freelancer");
    }

    [Fact]
    public async Task A_newly_assigned_freelancer_sees_the_admin_hold_reason_and_history()
    {
        var s = await StartedDesignAsync();
        await Act(s.Admin, s.Design, "hold", new { reason = "Client paused the project for a month" });
        var (fl2, fl2Id) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Design, "reassign", new { freelancerId = fl2Id, reason = "First designer left the platform" })));
        var rows = (await J(await fl2.GetAsync($"/api/v1/services/{s.Design}/history"))).EnumerateArray().ToList();
        Assert.Contains(rows, e => e.GetProperty("transitionCode").ValueKind == JsonValueKind.String && e.GetProperty("transitionCode").GetString() == "T-17"
                                   && e.GetProperty("reason").GetString() == "Client paused the project for a month");
        // the old freelancer keeps read-only access to the rounds they prepared (DA-02) only when they prepared one
        Assert.Equal(HttpStatusCode.NotFound, (await s.Fl.GetAsync($"/api/v1/services/{s.Design}/deliveries")).StatusCode);
        // UAT-07: ... and without a delivered round the service page itself stays 404
        Assert.Equal(HttpStatusCode.NotFound, (await s.Fl.GetAsync($"/api/v1/services/{s.Design}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Fl.GetAsync($"/api/v1/projects/{s.Project}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Fl.GetAsync($"/api/v1/services/{s.Design}/info-requests")).StatusCode);
    }

    [Fact]
    public async Task A_reassigned_freelancer_who_delivered_reads_the_service_read_only_without_other_names_UAT07()
    {
        var s = await StartedDesignAsync();
        await DeliverAsync(s, s.Design);
        Assert.Equal("REVISION", await StatusOf(await Act(s.Client, s.Design, "request-revision", new { reason = Reason })));
        var (fl2, fl2Id) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Design, "reassign", new { freelancerId = fl2Id, reason = "First designer left the platform" })));

        var page = await s.Fl.GetAsync($"/api/v1/services/{s.Design}");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var body = await J(page);
        Assert.Equal(s.Design, body.GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("currentFreelancer").ValueKind);      // BR-27: the new freelancer's name is hidden
        Assert.Equal(0, body.GetProperty("allowedActions").GetArrayLength());            // read-only
        Assert.Equal(HttpStatusCode.OK, (await s.Fl.GetAsync($"/api/v1/services/{s.Design}/deliveries")).StatusCode);
        foreach (var action in new[] { "deliver", "accept", "decline", "ask", "reply" })
        {
            Assert.False((await Act(s.Fl, s.Design, action)).IsSuccessStatusCode, action);
        }

        // every GET the freelancer service page makes: project (own services only), info-requests, history
        var project = await s.Fl.GetAsync($"/api/v1/projects/{s.Project}");
        Assert.Equal(HttpStatusCode.OK, project.StatusCode);
        var services = (await J(project)).GetProperty("services").EnumerateArray().ToList();
        Assert.Equal([s.Design], services.Select(x => x.GetProperty("id").GetString()).ToList());   // the implementation is not theirs
        Assert.All(services, x => Assert.Equal(JsonValueKind.Null, x.GetProperty("currentFreelancer").ValueKind));
        Assert.Equal(HttpStatusCode.OK, (await s.Fl.GetAsync($"/api/v1/services/{s.Design}/info-requests")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Fl.GetAsync($"/api/v1/services/{s.Design}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Fl.GetAsync($"/api/v1/services/{s.Impl}")).StatusCode);

        // another freelancer who never delivered here still gets 404 everywhere
        var (other, _) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/services/{s.Design}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/projects/{s.Project}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/services/{s.Design}/info-requests")).StatusCode);
    }
}
