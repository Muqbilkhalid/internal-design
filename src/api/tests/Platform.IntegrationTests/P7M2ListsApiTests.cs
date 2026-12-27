using System.Diagnostics;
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
/// p7 M2 t1: the role dashboards (FR-67, FR-68, G12), the filters of <c>GET /projects</c> (FR-65) and the chat fields of the project list (G2),
/// through the API on dsr_dev. Users are qa-p7m2-* and are removed afterwards.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class P7M2ListsApiTests(ApiFactory factory) : IAsyncLifetime
{
    private readonly List<Guid> _userIds = [];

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
            alter table app.chat_messages disable trigger trg_chat_messages_immutable;
            alter table app.chat_message_attachments disable trigger trg_chat_message_attachments_guard;
            create temp table p as select id from app.projects where client_id = any(@ids);
            delete from app.chat_message_attachments where message_id in (select m.id from app.chat_messages m join app.conversations c on c.id = m.conversation_id where c.project_id in (select id from p));
            delete from app.chat_read_markers where user_id = any(@ids);
            delete from app.chat_messages where conversation_id in (select id from app.conversations where project_id in (select id from p));
            delete from app.conversations where project_id in (select id from p);
            delete from app.assignment_history where project_id in (select id from p);
            delete from app.service_status_history where project_id in (select id from p);
            delete from app.audit_log where actor_user_id = any(@ids) or project_id in (select id from p);
            alter table app.chat_messages enable trigger trg_chat_messages_immutable;
            alter table app.chat_message_attachments enable trigger trg_chat_message_attachments_guard;
            alter table app.service_status_history enable trigger trg_service_status_history_append_only;
            alter table app.assignment_history enable trigger trg_assignment_history_append_only;
            alter table app.audit_log enable trigger trg_audit_log_append_only;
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
        var email = $"qa-p7m2-{id:N}@test.local";
        await using (var c = await OpenAsync())
        {
            var sql = "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, security_stamp, preferred_language) " +
                      "values (@id, @id::text, @id::text, @fn, @e, @ne, true, 'x', 'EN'); insert into app.role_grants (id, user_id, role) values (@g, @id, @r);";
            if (workRoles is not null)
            {
                sql += "insert into app.freelancer_profiles (user_id) values (@id);";
                sql += string.Concat(workRoles.Select((_, i) => $"insert into app.freelancer_work_roles (freelancer_id, work_role) values (@id, @w{i});"));
                sql += string.Concat(catalogIds.Select((_, i) => $"insert into app.freelancer_services (freelancer_id, catalog_service_id) values (@id, @cs{i});"));
            }

            await using var cmd = new NpgsqlCommand(sql, c);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("fn", $"qa-p7m2 {role} {id.ToString("N")[^6..]}");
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

    private static async Task<string> StatusOf(HttpResponseMessage r) => (await J(r)).GetProperty("status").GetString()!;

    private static Task<HttpResponseMessage> Act(HttpClient c, string service, string action, object? body = null)
        => c.PostAsJsonAsync($"/api/v1/services/{service}/actions/{action}", body ?? new { });

    private static async Task<string> LookupIdAsync(HttpClient c, string type) => (await J(await c.GetAsync($"/api/v1/lookups/{type}")))[0].GetProperty("id").GetString()!;

    private sealed record Scenario(HttpClient Client, Guid ClientId, HttpClient Admin, Guid AdminId, HttpClient Fl, Guid FlId, string Project, string Design, string D, string City);

    /// <summary>A client's project with one design service, submitted. A fresh freelancer is enabled for the design service.</summary>
    private async Task<Scenario> StartAsync(bool submit = true)
    {
        var (client, clientId) = await UserAsync("CLIENT");
        var (admin, adminId) = await UserAsync("ADMIN");
        var all = (await J(await client.GetAsync("/api/v1/catalog/services"))).EnumerateArray().ToList();
        var d = all.First(s => s.GetProperty("code").GetString()!.StartsWith("D-", StringComparison.Ordinal)).GetProperty("id").GetString()!;
        var (fl, flId) = await UserAsync("FREELANCER", ["DESIGNER"], d);
        var city = await LookupIdAsync(client, "cities");
        var body = new { title = "Villa qa-p7m2", propertyTypeId = await LookupIdAsync(client, "property-types"), cityId = city, totalAreaM2 = 250, requirements = "Modern living room" };
        var p = (await J(await client.PostAsJsonAsync("/api/v1/projects", body))).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/projects/{p}/services", new { catalogServiceId = d })).StatusCode);
        var design = (await J(await client.GetAsync($"/api/v1/projects/{p}"))).GetProperty("services")[0].GetProperty("id").GetString()!;
        if (submit)
        {
            var submitted = await client.PostAsync($"/api/v1/projects/{p}/submit", null);
            Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync());
        }

        return new Scenario(client, clientId, admin, adminId, fl, flId, p, design, d, city);
    }

    private static async Task<Scenario> OfferedAsync(Scenario s)
    {
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId })));
        return s;
    }

    private static async Task<Scenario> AcceptedAsync(Scenario s)
    {
        await OfferedAsync(s);
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Fl, s.Design, "accept")));
        return s;
    }

    private static async Task<List<JsonElement>> ItemsAsync(HttpClient c, string url)
    {
        var r = await c.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await J(r)).GetProperty("items").EnumerateArray().ToList();
    }

    private static async Task<JsonElement?> FindAsync(HttpClient c, string url, string projectId)
        => (await ItemsAsync(c, url)).Cast<JsonElement?>().FirstOrDefault(i => i!.Value.GetProperty("id").GetString() == projectId);

    private async Task SqlAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var c = await OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (name, value) in args) { cmd.Parameters.AddWithValue(name, value); }
        await cmd.ExecuteNonQueryAsync();
    }

    // ---------- G2: chat fields on the project list ----------

    [Fact]
    public async Task The_project_list_carries_unread_count_last_message_time_and_preview_per_role()
    {
        var s = await AcceptedAsync(await StartAsync());
        var longText = new string('x', 120);
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = "hello designer" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = longText })).StatusCode);

        var forFl = (await FindAsync(s.Fl, "/api/v1/projects", s.Project))!.Value;
        Assert.Equal(2, forFl.GetProperty("unreadMessages").GetInt32());
        Assert.Equal(new string('x', 80), forFl.GetProperty("lastMessagePreview").GetString());
        Assert.True(forFl.GetProperty("lastMessageAt").GetDateTimeOffset() > DateTimeOffset.UtcNow.AddMinutes(-5));

        var forClient = (await FindAsync(s.Client, "/api/v1/projects", s.Project))!.Value;
        Assert.Equal(0, forClient.GetProperty("unreadMessages").GetInt32());   // own messages are never unread
        var forAdmin = (await FindAsync(s.Admin, $"/api/v1/projects?q={Uri.EscapeDataString("Villa qa-p7m2")}&pageSize=100", s.Project));
        Assert.Equal(2, forAdmin!.Value.GetProperty("unreadMessages").GetInt32());

        // ?hasUnread=true keeps the chat with unread messages, then drops it once the freelancer has read it
        Assert.NotNull(await FindAsync(s.Fl, "/api/v1/projects?hasUnread=true", s.Project));
        Assert.Null(await FindAsync(s.Client, "/api/v1/projects?hasUnread=true", s.Project));
        Assert.Equal(HttpStatusCode.OK, (await s.Fl.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages/read", new { })).StatusCode);
        Assert.Null(await FindAsync(s.Fl, "/api/v1/projects?hasUnread=true", s.Project));
        var read = (await FindAsync(s.Fl, "/api/v1/projects", s.Project))!.Value;
        Assert.Equal(0, read.GetProperty("unreadMessages").GetInt32());
        Assert.Equal(new string('x', 80), read.GetProperty("lastMessagePreview").GetString());
    }

    [Fact]
    public async Task A_project_without_messages_has_zero_unread_and_no_last_message_and_sort_by_last_message_puts_active_chats_first()
    {
        var quiet = await AcceptedAsync(await StartAsync());
        var item = (await FindAsync(quiet.Client, "/api/v1/projects", quiet.Project))!.Value;
        Assert.Equal(0, item.GetProperty("unreadMessages").GetInt32());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("lastMessageAt").ValueKind);

        // a second project of the same client with a message sorts before the quiet one
        var body = new { title = "Flat qa-p7m2", propertyTypeId = await LookupIdAsync(quiet.Client, "property-types"), cityId = quiet.City, totalAreaM2 = 90, requirements = "Kitchen" };
        var p2 = (await J(await quiet.Client.PostAsJsonAsync("/api/v1/projects", body))).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Created, (await quiet.Client.PostAsJsonAsync($"/api/v1/projects/{p2}/services", new { catalogServiceId = quiet.D })).StatusCode);
        Assert.True((await quiet.Client.PostAsync($"/api/v1/projects/{p2}/submit", null)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Created, (await quiet.Client.PostAsJsonAsync($"/api/v1/projects/{p2}/messages", new { body = "first" })).StatusCode);

        var ids = (await ItemsAsync(quiet.Client, "/api/v1/projects?sort=-lastMessageAt")).Select(i => i.GetProperty("id").GetString()).ToList();
        Assert.Equal([p2, quiet.Project], ids);
        Assert.Equal(HttpStatusCode.BadRequest, (await quiet.Client.GetAsync("/api/v1/projects?sort=nonsense")).StatusCode);
    }

    // ---------- FR-65 filters and scope ----------

    [Fact]
    public async Task Project_filters_status_past_type_service_city_and_dates_narrow_the_client_list()
    {
        var s = await AcceptedAsync(await StartAsync());
        var other = Guid.NewGuid().ToString();
        var c = s.Client;
        Assert.NotNull(await FindAsync(c, "/api/v1/projects?status=ACTIVE", s.Project));
        Assert.Null(await FindAsync(c, "/api/v1/projects?status=COMPLETED", s.Project));
        Assert.NotNull(await FindAsync(c, "/api/v1/projects?past=false", s.Project));
        Assert.Null(await FindAsync(c, "/api/v1/projects?past=true", s.Project));
        Assert.NotNull(await FindAsync(c, "/api/v1/projects?type=design", s.Project));
        Assert.Null(await FindAsync(c, "/api/v1/projects?type=IMPLEMENTATION", s.Project));
        Assert.NotNull(await FindAsync(c, $"/api/v1/projects?catalogServiceId={s.D}", s.Project));
        Assert.Null(await FindAsync(c, $"/api/v1/projects?catalogServiceId={other}", s.Project));
        Assert.NotNull(await FindAsync(c, "/api/v1/projects?serviceStatus=IN_PROGRESS,REVISION", s.Project));
        Assert.Null(await FindAsync(c, "/api/v1/projects?serviceStatus=COMPLETED", s.Project));
        Assert.NotNull(await FindAsync(c, $"/api/v1/projects?cityId={s.City}", s.Project));
        Assert.Null(await FindAsync(c, $"/api/v1/projects?cityId={other}", s.Project));

        var from = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddHours(-1).ToString("o"));
        var to = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddHours(1).ToString("o"));
        var past = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-30).ToString("o"));
        Assert.NotNull(await FindAsync(c, $"/api/v1/projects?createdFrom={from}&createdTo={to}", s.Project));
        Assert.Null(await FindAsync(c, $"/api/v1/projects?createdTo={past}", s.Project));
        Assert.NotNull(await FindAsync(c, $"/api/v1/projects?updatedFrom={from}", s.Project));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/v1/projects?createdFrom={to}&createdTo={from}")).StatusCode);

        // a completed project is "past"
        await SqlAsync("update app.projects set status = 'COMPLETED', closed_at = now() where id = @id", ("id", Guid.Parse(s.Project)));
        Assert.NotNull(await FindAsync(c, "/api/v1/projects?past=true", s.Project));
        Assert.Null(await FindAsync(c, "/api/v1/projects?past=false", s.Project));
    }

    [Fact]
    public async Task Invalid_filter_values_and_paging_are_400_validation_failed()
    {
        var s = await StartAsync();
        foreach (var url in new[] { "status=NOPE", "type=BOTH", "serviceStatus=NOPE", "page=0", "pageSize=101", "serviceStatus=DRAFT&sort=-updatedAt" })
        {
            var r = await s.Admin.GetAsync($"/api/v1/projects?{url}");
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal("validation_failed", (await J(r)).GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task The_freelancer_filter_is_admin_only_and_other_roles_get_400()
    {
        var s = await AcceptedAsync(await StartAsync());
        var (fl2, fl2Id) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        Assert.NotNull(await FindAsync(s.Admin, $"/api/v1/projects?freelancerId={s.FlId}&pageSize=100", s.Project));
        Assert.Null(await FindAsync(s.Admin, $"/api/v1/projects?freelancerId={fl2Id}&pageSize=100", s.Project));
        foreach (var who in new[] { s.Client, s.Fl })
        {
            var r = await who.GetAsync($"/api/v1/projects?freelancerId={s.FlId}");
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal("validation_failed", (await J(r)).GetProperty("code").GetString());
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/v1/projects")).StatusCode);
        Assert.Empty(await ItemsAsync(fl2, "/api/v1/projects"));
    }

    [Fact]
    public async Task Each_role_sees_only_its_own_scope_in_the_project_list()
    {
        var s = await OfferedAsync(await StartAsync());
        var draft = await StartAsync(submit: false);
        var (otherClient, _) = await UserAsync("CLIENT");
        var (otherFl, _) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);

        Assert.Null(await FindAsync(otherClient, "/api/v1/projects?pageSize=100", s.Project));
        Assert.Null(await FindAsync(otherFl, "/api/v1/projects?pageSize=100", s.Project));
        Assert.NotNull(await FindAsync(s.Fl, "/api/v1/projects", s.Project));   // the offered freelancer sees the project
        Assert.NotNull(await FindAsync(draft.Client, "/api/v1/projects", draft.Project));   // a client sees their own draft
        Assert.Null(await FindAsync(draft.Admin, "/api/v1/projects?pageSize=100", draft.Project));   // an admin never sees drafts
        Assert.Null(await FindAsync(draft.Fl, "/api/v1/projects?pageSize=100", draft.Project));

        // service filters never reach other freelancers' services: this freelancer holds no COMPLETED service
        Assert.Null(await FindAsync(s.Fl, "/api/v1/projects?serviceStatus=SUBMITTED", s.Project));
        Assert.NotNull(await FindAsync(s.Fl, "/api/v1/projects?serviceStatus=PENDING_ACCEPTANCE", s.Project));
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Fl.GetAsync("/api/v1/projects?serviceStatus=DRAFT")).StatusCode);
    }

    [Fact]
    public async Task The_services_list_gets_the_past_filter_and_a_client_can_filter_unrated_completed_services()
    {
        var s = await AcceptedAsync(await StartAsync());
        Assert.DoesNotContain(await ItemsAsync(s.Client, "/api/v1/services?past=true"), i => i.GetProperty("id").GetString() == s.Design);
        Assert.Contains((await ItemsAsync(s.Client, "/api/v1/services?past=false")), i => i.GetProperty("id").GetString() == s.Design);
        await SqlAsync("update app.project_services set status = 'COMPLETED', completed_at = now() where id = @id", ("id", Guid.Parse(s.Design)));
        Assert.Contains(await ItemsAsync(s.Client, "/api/v1/services?past=true"), i => i.GetProperty("id").GetString() == s.Design);
        Assert.Contains(await ItemsAsync(s.Client, "/api/v1/services?unrated=true"), i => i.GetProperty("id").GetString() == s.Design);
        var dash = await J(await s.Client.GetAsync("/api/v1/dashboard/client"));
        Assert.Contains(dash.GetProperty("toRate").EnumerateArray(), i => i.GetProperty("id").GetString() == s.Design);
        Assert.True(dash.GetProperty("counts").GetProperty("completedServices").GetInt32() >= 1);
    }

    // ---------- dashboards ----------

    [Fact]
    public async Task The_admin_dashboard_shows_tiles_services_by_status_oldest_submitted_and_the_workload_with_ratings()
    {
        var s = await StartAsync();   // SUBMITTED
        var timer = Stopwatch.StartNew();
        var response = await s.Admin.GetAsync("/api/v1/admin/dashboard");
        timer.Stop();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dash = await J(response);
        Assert.True(timer.ElapsedMilliseconds < 1000, $"admin dashboard took {timer.ElapsedMilliseconds} ms");
        var tiles = dash.GetProperty("tiles");
        Assert.True(tiles.GetProperty("submittedWaiting").GetInt32() >= 1);
        foreach (var name in new[] { "offersOlderThan48h", "revisionLimitCases", "clientsInactiveOver3Days", "onHold", "pendingHandoverApprovals" })
        {
            Assert.True(tiles.GetProperty(name).GetInt32() >= 0, name);
        }

        Assert.True(dash.GetProperty("servicesByStatus").GetProperty("SUBMITTED").GetInt32() >= 1);
        Assert.False(dash.GetProperty("servicesByStatus").TryGetProperty("DRAFT", out _));
        Assert.True(dash.GetProperty("oldestSubmitted").GetArrayLength() is >= 1 and <= 5);
        // the workload list is capped at 200 and sorted by load, so give the freelancer an offer to be sure they are listed
        await OfferedAsync(s);
        var after = (await J(await s.Admin.GetAsync("/api/v1/admin/dashboard"))).GetProperty("workload").EnumerateArray().First(w => w.GetProperty("freelancerId").GetString() == s.FlId.ToString());
        Assert.Equal(1, after.GetProperty("pendingOffers").GetInt32());
        Assert.Equal(0, after.GetProperty("active").GetInt32());
        Assert.Equal(JsonValueKind.Null, after.GetProperty("averageRating").ValueKind);
        Assert.Equal("DESIGNER", after.GetProperty("workRoles")[0].GetString());
    }

    [Fact]
    public async Task The_admin_dashboard_counts_old_offers_inactive_clients_and_revision_limit_cases()
    {
        var offer = await OfferedAsync(await StartAsync());
        var limit = await AcceptedAsync(await StartAsync());
        var before = (await J(await offer.Admin.GetAsync("/api/v1/admin/dashboard"))).GetProperty("tiles");
        // Far in the past: the list is oldest first and capped, and the shared test database keeps older QA offers (t24 F-1).
        await SqlAsync("update app.project_services set status_changed_at = now() - interval '3650 days' where id = @id", ("id", Guid.Parse(offer.Design)));
        await SqlAsync("update app.project_services set status = 'DELIVERED', revisions_used = 3, revisions_allowed = 3, status_changed_at = now() - interval '4 days' where id = @id", ("id", Guid.Parse(limit.Design)));

        var dash = await J(await offer.Admin.GetAsync("/api/v1/admin/dashboard"));
        var tiles = dash.GetProperty("tiles");
        // At least +1: other test classes run at the same time on the shared test database and can add their own cases.
        Assert.True(tiles.GetProperty("offersOlderThan48h").GetInt32() >= before.GetProperty("offersOlderThan48h").GetInt32() + 1);
        Assert.True(tiles.GetProperty("revisionLimitCases").GetInt32() >= before.GetProperty("revisionLimitCases").GetInt32() + 1);
        Assert.True(tiles.GetProperty("clientsInactiveOver3Days").GetInt32() >= before.GetProperty("clientsInactiveOver3Days").GetInt32() + 1);
        Assert.Contains(dash.GetProperty("offersOlderThan48h").EnumerateArray(), i => i.GetProperty("id").GetString() == offer.Design);
        Assert.Contains(dash.GetProperty("revisionLimitCases").EnumerateArray(), i => i.GetProperty("id").GetString() == limit.Design);

        // the client of the delivered service has an item that waits for them; the freelancer waits on the client
        var clientDash = await J(await limit.Client.GetAsync("/api/v1/dashboard/client"));
        Assert.Contains(clientDash.GetProperty("needsMyAction").EnumerateArray(), i => i.GetProperty("id").GetString() == limit.Design);
        Assert.Equal(1, clientDash.GetProperty("servicesAwaitingClient").GetInt32());
        var flDash = await J(await limit.Fl.GetAsync("/api/v1/dashboard/freelancer"));
        Assert.Contains(flDash.GetProperty("waitingOnClient").EnumerateArray(), i => i.GetProperty("id").GetString() == limit.Design);
        Assert.Equal(1, flDash.GetProperty("counts").GetProperty("awaitingClient").GetInt32());
    }

    [Fact]
    public async Task The_freelancer_dashboard_lists_offers_and_active_work_and_never_contains_a_rating()
    {
        var s = await OfferedAsync(await StartAsync());
        var timer = Stopwatch.StartNew();
        var first = await s.Fl.GetAsync("/api/v1/dashboard/freelancer");
        timer.Stop();
        Assert.True(timer.ElapsedMilliseconds < 1000, $"freelancer dashboard took {timer.ElapsedMilliseconds} ms");
        var json = await first.Content.ReadAsStringAsync();
        Assert.DoesNotContain("rating", json, StringComparison.OrdinalIgnoreCase);
        var dash = JsonDocument.Parse(json).RootElement;
        Assert.Equal(s.Design, dash.GetProperty("pendingOffers")[0].GetProperty("id").GetString());
        Assert.Equal(1, dash.GetProperty("counts").GetProperty("pendingOffers").GetInt32());
        Assert.Equal(0, dash.GetProperty("counts").GetProperty("active").GetInt32());

        await Act(s.Fl, s.Design, "accept");
        var accepted = await J(await s.Fl.GetAsync("/api/v1/dashboard/freelancer"));
        Assert.Empty(accepted.GetProperty("pendingOffers").EnumerateArray());
        Assert.Equal(s.Design, accepted.GetProperty("needsMyAction")[0].GetProperty("id").GetString());
        Assert.Equal(1, accepted.GetProperty("counts").GetProperty("active").GetInt32());

        // another freelancer sees none of it
        var (fl2, _) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        var empty = await J(await fl2.GetAsync("/api/v1/dashboard/freelancer"));
        Assert.Empty(empty.GetProperty("needsMyAction").EnumerateArray());
        Assert.Equal(0, empty.GetProperty("counts").GetProperty("active").GetInt32());
    }

    [Fact]
    public async Task The_client_dashboard_summarizes_own_projects_and_drafts_and_counts_unread_messages()
    {
        var s = await AcceptedAsync(await StartAsync());
        var draft = await J(await s.Client.PostAsJsonAsync("/api/v1/projects", new { title = "Idea qa-p7m2" }));
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/api/v1/dashboard/client")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await s.Fl.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = "hi client" })).StatusCode);

        var dash = await J(await s.Client.GetAsync("/api/v1/dashboard/client"));
        Assert.Equal(1, dash.GetProperty("unreadMessages").GetInt32());
        Assert.Equal(1, dash.GetProperty("counts").GetProperty("activeProjects").GetInt32());
        Assert.Equal(1, dash.GetProperty("counts").GetProperty("servicesInProgress").GetInt32());
        Assert.Equal(1, dash.GetProperty("projectsByStatus").GetProperty("ACTIVE").GetInt32());
        Assert.Equal(1, dash.GetProperty("projectsByStatus").GetProperty("DRAFT").GetInt32());
        var drafts = dash.GetProperty("drafts").EnumerateArray().ToList();
        Assert.Single(drafts);
        Assert.Equal(draft.GetProperty("id").GetString(), drafts[0].GetProperty("projectId").GetString());
        Assert.Equal(1, drafts[0].GetProperty("completedSteps").GetInt32());
        Assert.Empty(dash.GetProperty("needsMyAction").EnumerateArray());
        Assert.Empty(dash.GetProperty("toRate").EnumerateArray());

        // another client's dashboard is empty
        var (other, _) = await UserAsync("CLIENT");
        var otherDash = await J(await other.GetAsync("/api/v1/dashboard/client"));
        Assert.Equal(0, otherDash.GetProperty("counts").GetProperty("activeProjects").GetInt32());
        Assert.Equal(0, otherDash.GetProperty("unreadMessages").GetInt32());
    }

    [Fact]
    public async Task Dashboards_are_role_protected_on_the_server()
    {
        var s = await StartAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Client.GetAsync("/api/v1/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Fl.GetAsync("/api/v1/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.GetAsync("/api/v1/dashboard/freelancer")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Client.GetAsync("/api/v1/dashboard/freelancer")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Fl.GetAsync("/api/v1/dashboard/client")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.GetAsync("/api/v1/dashboard/client")).StatusCode);
        foreach (var url in new[] { "/api/v1/admin/dashboard", "/api/v1/dashboard/client", "/api/v1/dashboard/freelancer" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
        }
    }
}
