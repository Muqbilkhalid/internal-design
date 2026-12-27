using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Application;
using Platform.Modules.Notifications.Application;

namespace Platform.IntegrationTests;

/// <summary>
/// p7 M1 t3: the notification engine (FR-57..FR-60, SRS §7) on dsr_dev. Rules per N-event (recipients and channels), the dispatcher's
/// rules (actor skipped, deactivated skipped, push to clients with ids only, email opt-out), language, the inbox endpoints and their
/// authorization, device tokens and preferences. Users are qa-p7m1-* and are removed afterwards.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class P7NotificationsApiTests(ApiFactory factory) : IAsyncLifetime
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
            delete from app.notification_dispatches where recipient_user_id = any(@ids) or outbox_message_id in (select id from app.outbox_messages where payload->>'projectId' in (select id::text from p) or aggregate_id in (select id from p));
            delete from app.notifications where user_id = any(@ids) or project_id in (select id from p);
            delete from app.outbox_messages where payload->>'projectId' in (select id::text from p) or aggregate_id in (select id from p);
            delete from app.user_devices where user_id = any(@ids);
            delete from app.notification_preferences where user_id = any(@ids);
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
            delete from app.service_info_requests where project_service_id in (select id from app.project_services where project_id in (select id from p));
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

    private async Task ExecAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var c = await OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (name, value) in args) { cmd.Parameters.AddWithValue(name, value); }
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<long> CountAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var c = await OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (name, value) in args) { cmd.Parameters.AddWithValue(name, value); }
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    /// <summary>Leftover events of other tests must not be handled here (they would notify the real dev admin).</summary>
    private Task QuarantineStaleOutboxAsync()
        => ExecAsync("update app.outbox_messages set status = 'PROCESSED', processed_at = now() where status in ('PENDING','FAILED','PROCESSING') and event_code like 'N-%'; " +
                     // stale email/push dispatches would fill the 100-row batch of SendDueAsync (oldest first) and starve this test's rows
                     "update app.notification_dispatches set status = 'SKIPPED' where status in ('PENDING','FAILED','SENDING') and channel <> 'IN_APP'");

    private static string EmailOf(Guid id) => $"qa-p7m1-{id:N}@test.local";

    private async Task<(HttpClient Http, Guid Id)> UserAsync(string role, string language = "EN", string[]? workRoles = null, params string[] catalogIds)
    {
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var email = EmailOf(id);
        await using (var c = await OpenAsync())
        {
            var sql = "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, security_stamp, preferred_language) " +
                      "values (@id, @id::text, @id::text, @fn, @e, @ne, true, 'x', @lang); insert into app.role_grants (id, user_id, role) values (@g, @id, @r);";
            if (workRoles is not null)
            {
                sql += "insert into app.freelancer_profiles (user_id) values (@id);";
                sql += string.Concat(workRoles.Select((_, i) => $"insert into app.freelancer_work_roles (freelancer_id, work_role) values (@id, @w{i});"));
                sql += string.Concat(catalogIds.Select((_, i) => $"insert into app.freelancer_services (freelancer_id, catalog_service_id) values (@id, @cs{i});"));
            }

            await using var cmd = new NpgsqlCommand(sql, c);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("fn", $"qa-p7m1 {role} {id.ToString("N")[^6..]}");
            cmd.Parameters.AddWithValue("e", email);
            cmd.Parameters.AddWithValue("ne", email.ToUpperInvariant());
            cmd.Parameters.AddWithValue("g", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("r", role);
            cmd.Parameters.AddWithValue("lang", language);
            for (var i = 0; workRoles is not null && i < workRoles.Length; i++) { cmd.Parameters.AddWithValue($"w{i}", workRoles[i]); }
            for (var i = 0; workRoles is not null && i < catalogIds.Length; i++) { cmd.Parameters.AddWithValue($"cs{i}", Guid.Parse(catalogIds[i])); }
            await cmd.ExecuteNonQueryAsync();
        }

        var client = factory.CreateClient();
        var token = factory.Services.GetRequiredService<JwtTokenService>().CreateAccessToken(id, [char.ToUpperInvariant(role[0]) + role[1..].ToLowerInvariant()], language, role == "ADMIN" ? ["pwd", "mfa"] : ["pwd"]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, id);
    }

    private static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string> StatusOf(HttpResponseMessage r) => (await J(r)).GetProperty("status").GetString()!;

    private static Task<HttpResponseMessage> Act(HttpClient c, string service, string action, object? body = null)
        => c.PostAsJsonAsync($"/api/v1/services/{service}/actions/{action}", body ?? new { });

    private static async Task<string> LookupIdAsync(HttpClient c, string type) => (await J(await c.GetAsync($"/api/v1/lookups/{type}")))[0].GetProperty("id").GetString()!;

    private sealed record Scenario(HttpClient Client, Guid ClientId, HttpClient Admin, Guid AdminId, HttpClient Fl, Guid FlId, string Project, string Design, string D);

    private async Task<Scenario> StartAsync(bool submit = true, string flLanguage = "EN")
    {
        var (client, clientId) = await UserAsync("CLIENT");
        var (admin, adminId) = await UserAsync("ADMIN");
        var all = (await J(await client.GetAsync("/api/v1/catalog/services"))).EnumerateArray().ToList();
        var d = all.First(s => s.GetProperty("code").GetString()!.StartsWith("D-", StringComparison.Ordinal)).GetProperty("id").GetString()!;
        var (fl, flId) = await UserAsync("FREELANCER", flLanguage, ["DESIGNER"], d);
        var body = new { title = "Villa", propertyTypeId = await LookupIdAsync(client, "property-types"), cityId = await LookupIdAsync(client, "cities"), totalAreaM2 = 250, requirements = "Modern living room" };
        var p = (await J(await client.PostAsJsonAsync("/api/v1/projects", body))).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/projects/{p}/services", new { catalogServiceId = d })).StatusCode);
        var design = (await J(await client.GetAsync($"/api/v1/projects/{p}"))).GetProperty("services")[0].GetProperty("id").GetString()!;
        if (submit)
        {
            var submitted = await client.PostAsync($"/api/v1/projects/{p}/submit", null);
            Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync());
        }

        return new Scenario(client, clientId, admin, adminId, fl, flId, p, design, d);
    }

    private async Task<(int Processed, int Sent)> RunDispatcherAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
        // dev has many admin accounts left by the 40k load (each event mails all of them), so one batch of 100 is not enough: drain
        var processed = 0;
        for (int n; (n = await dispatcher.ProcessOutboxAsync(CancellationToken.None)) > 0 && processed < 10_000;) { processed += n; }
        var sent = 0;
        for (int n; (n = await dispatcher.SendDueAsync(CancellationToken.None)) > 0 && sent < 10_000;) { sent += n; }
        return (processed, sent);
    }

    private static async Task<List<JsonElement>> InboxAsync(HttpClient c, string query = "")
    {
        var r = await c.GetAsync("/api/v1/notifications" + query);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await J(r)).GetProperty("items").EnumerateArray().ToList();
    }

    private static string[] Codes(IEnumerable<JsonElement> items) => items.Select(i => i.GetProperty("eventCode").GetString()!).ToArray();

    // ---------- rules per N-event ----------

    private static string Format(Channels c) => string.Join(',', new[] { (Channels.InApp, "IA"), (Channels.Email, "EM"), (Channels.Push, "PU") }.Where(x => c.HasFlag(x.Item1)).Select(x => x.Item2));

    private static string Flatten(IEnumerable<Rule> rules) => string.Join(';', rules.Select(r => $"{r.Audience}={Format(r.Channels)}").OrderBy(x => x, StringComparer.Ordinal));

    [Theory]
    [InlineData("N-01", null, "Admins=IA,EM")]
    [InlineData("N-02", null, "Freelancer=IA,EM")]
    [InlineData("N-03", null, "Admins=IA;Client=IA,EM,PU")]
    [InlineData("N-04", null, "Admins=IA,EM")]
    [InlineData("N-05", null, "Admins=IA;Freelancer=IA,EM")]
    [InlineData("N-06", null, "Client=IA,EM,PU")]
    [InlineData("N-07", "T-09", "Admins=IA;Freelancer=IA,EM")]
    [InlineData("N-07", "T-10", "Admins=IA,EM;Freelancer=IA,EM")]
    [InlineData("N-08", null, "Admins=IA,EM")]
    [InlineData("N-09", null, "Client=IA,EM,PU")]
    [InlineData("N-10", null, "Freelancer=IA,EM")]
    [InlineData("N-11", null, "Client=IA,EM,PU")]
    [InlineData("N-12", null, "Admins=IA;Freelancer=IA,EM")]
    [InlineData("N-13", null, "Admins=IA;Client=IA")]
    [InlineData("N-14", null, "Client=IA,PU;Freelancer=IA,EM")]
    [InlineData("N-15", null, "Admins=IA;Client=IA,EM,PU;Freelancer=IA,EM")]
    [InlineData("N-16", "T-17", "Client=IA,EM,PU;Freelancer=IA,EM")]
    [InlineData("N-17", null, "Admins=IA;Client=IA,EM,PU;Freelancer=IA,EM")]
    [InlineData("N-18", null, "Client=IA,PU;PreviousFreelancer=IA,EM")]
    [InlineData("N-19", null, "Participants=IA,PU")]
    [InlineData("N-21", "OFFER_48H", "Admins=IA;Freelancer=IA,EM")]
    [InlineData("N-21", "CLIENT_3D", "Admins=IA;Client=IA,EM,PU")]
    [InlineData("N-22", null, "TheUser=EM")]
    public void The_rules_table_matches_SRS_section_7(string eventCode, string? variant, string expected)
        => Assert.Equal(expected, Flatten(NotificationRules.For(eventCode, variant)));

    [Fact]
    public void Every_event_except_the_removed_N_20_has_rules_and_N_20_has_none()
    {
        Assert.Equal(21, NotificationRules.EventCodes.Count);
        Assert.DoesNotContain("N-20", NotificationRules.EventCodes);
        Assert.All(NotificationRules.EventCodes, code => Assert.NotEmpty(NotificationRules.For(code, "OFFER_48H")));
        Assert.Empty(NotificationRules.For("N-20"));
        // the client is not told about an offer (DA-05) or a decline; no workflow category can be turned off
        Assert.DoesNotContain(NotificationRules.For("N-02"), r => r.Audience == Audience.Client);
        Assert.DoesNotContain(NotificationRules.For("N-04"), r => r.Audience == Audience.Client);
        Assert.Equal([NotificationRules.CategoryChat, NotificationRules.CategoryReminders], NotificationRules.Categories);
        Assert.All(NotificationRules.EventCodes.Where(c => c is not ("N-19" or "N-21")), c => Assert.Null(NotificationRules.CategoryOf(c)));
    }

    // ---------- recipients resolved by the dispatcher, per N-event ----------

    [Theory]
    [InlineData("N-01", null, "", "", "admin=IA,EM")]
    [InlineData("N-02", "T-03", "", "A", "flA=IA,EM")]
    [InlineData("N-02", "T-21", "B", "A", "flA=IA,EM")]
    [InlineData("N-03", "T-04", "", "A", "admin=IA;client=IA,EM,PU")]
    [InlineData("N-04", "T-05", "A", "", "admin=IA,EM")]
    [InlineData("N-05", "T-06", "", "A", "admin=IA;flA=IA,EM")]
    [InlineData("N-06", "T-08", "A", "A", "client=IA,EM,PU")]
    [InlineData("N-07", "T-09", "A", "A", "admin=IA;flA=IA,EM")]
    [InlineData("N-07", "T-10", "A", "", "admin=IA,EM;flA=IA,EM")]
    [InlineData("N-08", "T-07", "", "", "admin=IA,EM")]
    [InlineData("N-09", "T-11", "A", "A", "client=IA,EM,PU")]
    [InlineData("N-10", "T-12", "A", "A", "flA=IA,EM")]
    [InlineData("N-11", "T-13", "A", "A", "client=IA,EM,PU")]
    [InlineData("N-11", "T-15", "A", "A", "client=IA,EM,PU")]
    [InlineData("N-12", "T-14", "A", "A", "admin=IA;flA=IA,EM")]
    [InlineData("N-13", "T-14", "A", "A", "admin=IA;client=IA")]
    [InlineData("N-14", null, "", "A", "client=IA,PU;flA=IA,EM")]
    [InlineData("N-15", "T-16", "A", "A", "admin=IA;client=IA,EM,PU;flA=IA,EM")]
    [InlineData("N-16", "T-17", "A", "A", "client=IA,EM,PU;flA=IA,EM")]
    [InlineData("N-16", "T-18", "A", "A", "client=IA,EM,PU;flA=IA,EM")]
    [InlineData("N-17", "T-19", "", "", "admin=IA;client=IA,EM,PU")]
    [InlineData("N-17", "T-20", "A", "", "admin=IA;client=IA,EM,PU;flA=IA,EM")]
    [InlineData("N-18", "T-21", "B", "A", "client=IA,PU;flB=IA,EM")]
    [InlineData("N-21", "OFFER_48H", "", "A", "admin=IA;flA=IA,EM")]
    [InlineData("N-21", "CLIENT_3D", "", "", "admin=IA;client=IA,EM,PU")]
    [InlineData("N-22", null, "", "", "flA=EM")]
    public async Task The_dispatcher_resolves_recipients_and_channels_for_every_event(string eventCode, string? variant, string before, string after, string expected)
    {
        var s = await StartAsync(submit: false);
        var (_, flBId) = await UserAsync("FREELANCER", "EN", ["DESIGNER"], s.D);
        string? Who(string x) => x switch { "A" => s.FlId.ToString(), "B" => flBId.ToString(), _ => null };
        var payload = new Dictionary<string, string>
        {
            ["projectId"] = s.Project,
            ["serviceId"] = s.Design,
            [variant is not null && variant.StartsWith("T-", StringComparison.Ordinal) ? "transition" : "variant"] = variant ?? string.Empty,
            ["userId"] = s.FlId.ToString(),
        };
        if (Who(before) is { } b) { payload["freelancerBefore"] = b; }
        if (Who(after) is { } a) { payload["freelancerAfter"] = a; }
        if (variant is null) { payload.Remove("transition"); payload.Remove("variant"); }

        await using var scope = factory.Services.CreateAsyncScope();
        var plan = await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().PlanAsync(eventCode, eventCode == "N-01" ? Guid.Parse(s.Project) : Guid.Parse(s.Design), payload, CancellationToken.None);

        var labels = new Dictionary<Guid, string> { [s.ClientId] = "client", [s.AdminId] = "admin", [s.FlId] = "flA", [flBId] = "flB" };
        var mine = plan.Where(r => labels.ContainsKey(r.UserId)).Select(r => $"{labels[r.UserId]}={Format(r.Channels)}").OrderBy(x => x, StringComparer.Ordinal);
        Assert.Equal(expected, string.Join(';', mine));
    }

    [Fact]
    public async Task The_actor_is_never_told_and_push_goes_to_clients_only()
    {
        var s = await StartAsync();
        await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId });
        await Act(s.Fl, s.Design, "accept");
        await using var scope = factory.Services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
        var common = new Dictionary<string, string> { ["projectId"] = s.Project, ["serviceId"] = s.Design, ["freelancerAfter"] = s.FlId.ToString() };

        // chat message from the freelancer: the client is told (in-app + push), the sender and the admins are not
        var fromFl = await dispatcher.PlanAsync("N-19", Guid.NewGuid(), new Dictionary<string, string>(common) { ["actorUserId"] = s.FlId.ToString() }, CancellationToken.None);
        Assert.Equal([s.ClientId], fromFl.Select(r => r.UserId).ToArray());
        Assert.Equal(Channels.InApp | Channels.Push, fromFl.Single().Channels);

        // from the client: the freelancer is told in-app only (no push for a freelancer)
        var fromClient = await dispatcher.PlanAsync("N-19", Guid.NewGuid(), new Dictionary<string, string>(common) { ["actorUserId"] = s.ClientId.ToString() }, CancellationToken.None);
        Assert.Equal([s.FlId], fromClient.Select(r => r.UserId).ToArray());
        Assert.Equal(Channels.InApp, fromClient.Single().Channels);

        // an admin acting (hold, N-16): the admin is skipped, the client and the freelancer are told
        var hold = await dispatcher.PlanAsync("N-16", Guid.Parse(s.Design), new Dictionary<string, string>(common) { ["transition"] = "T-17", ["actorUserId"] = s.AdminId.ToString() }, CancellationToken.None);
        Assert.DoesNotContain(hold, r => r.UserId == s.AdminId);
        Assert.Contains(hold, r => r.UserId == s.ClientId && r.Channels.HasFlag(Channels.Push));
        Assert.DoesNotContain(hold, r => r.UserId == s.FlId && r.Channels.HasFlag(Channels.Push));
    }

    [Fact]
    public async Task A_deactivated_user_gets_nothing()
    {
        var s = await StartAsync(submit: false);
        await ExecAsync("update app.users set status = 'DEACTIVATED' where id = @id", ("id", s.FlId));
        await using var scope = factory.Services.CreateAsyncScope();
        var plan = await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().PlanAsync("N-02", Guid.Parse(s.Design),
            new Dictionary<string, string> { ["projectId"] = s.Project, ["serviceId"] = s.Design, ["transition"] = "T-03", ["freelancerAfter"] = s.FlId.ToString() }, CancellationToken.None);
        Assert.Empty(plan);
    }

    // ---------- the workflow raises the events, the inbox shows them ----------

    [Fact]
    public async Task Submit_assign_and_accept_notify_the_right_people_in_their_language_and_hide_the_offered_name()
    {
        await QuarantineStaleOutboxAsync();
        var s = await StartAsync(flLanguage: "AR");
        var token = $"qa-p7m1-token-{Guid.NewGuid():N}";
        Assert.Equal(HttpStatusCode.OK, (await s.Client.PostAsJsonAsync("/api/v1/me/devices", new { token, platform = "android", appVersion = "1.0.0" })).StatusCode);
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId })));
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Fl, s.Design, "accept")));
        var (processed, sent) = await RunDispatcherAsync();
        Assert.True(processed >= 3, $"processed {processed}");
        Assert.True(sent >= 3, $"sent {sent}");

        // client: only N-03, with the freelancer's name (it may show the name, SRS §7); nothing about the offer (DA-05)
        var client = await InboxAsync(s.Client);
        Assert.Equal(["N-03"], Codes(client));
        Assert.Equal("Freelancer accepted", client[0].GetProperty("title").GetString());
        Assert.Contains("qa-p7m1 FREELANCER", client[0].GetProperty("body").GetString());
        Assert.Equal($"/projects/{s.Project}/services/{s.Design}", client[0].GetProperty("link").GetProperty("route").GetString());

        // admin: the project submission and the acceptance, no name in the acceptance text, not the offer (N-02 is for the freelancer)
        var admin = await InboxAsync(s.Admin);
        Assert.Equal(["N-01", "N-03"], Codes(admin).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.DoesNotContain("qa-p7m1 FREELANCER", string.Concat(admin.Select(i => i.GetProperty("body").GetString())));

        // freelancer (Arabic): the offer in Arabic, their own accept is not echoed back
        var fl = await InboxAsync(s.Fl);
        Assert.Equal(["N-02"], Codes(fl));
        Assert.Equal("عرض خدمة جديد", fl[0].GetProperty("title").GetString());
        Assert.Equal($"/offers/{s.Design}", fl[0].GetProperty("link").GetProperty("route").GetString());

        // emails follow the recipient's language and carry no contact data of others
        var offerMail = factory.LastEmail(EmailOf(s.FlId), "notif.N-02");
        Assert.NotNull(offerMail);
        Assert.Equal("AR", offerMail.Language);
        Assert.Equal("عرض خدمة جديد", offerMail.Subject);
        var acceptMail = factory.LastEmail(EmailOf(s.ClientId), "notif.N-03");
        Assert.NotNull(acceptMail);
        Assert.Equal("EN", acceptMail.Language);
        Assert.Null(factory.LastEmail(EmailOf(s.ClientId), "notif.N-02"));   // the client is not told about the offer

        // push: only the client's device, ids and the event code only
        var push = Assert.Single(factory.Pushes, p => p.Token == token);
        Assert.Equal("N-03", push.EventCode);
        Assert.Equal("android", push.Platform, ignoreCase: true);
        Assert.All(push.Data.Keys, k => Assert.Contains(k, new[] { "eventCode", "projectId", "serviceId" }));
        Assert.DoesNotContain("qa-p7m1", string.Concat(push.Data.Values));
        Assert.Equal(0, await CountAsync("select count(*) from app.notification_dispatches where channel = 'PUSH' and recipient_user_id = any(@ids)", ("ids", new[] { s.FlId, s.AdminId })));

        // the same events are not handled twice
        var again = await RunDispatcherAsync();
        Assert.Equal(0, again.Processed);
        Assert.Single(await InboxAsync(s.Client));
    }

    [Fact]
    public async Task Hold_resume_and_cancel_raise_N_16_and_N_17_for_client_and_freelancer()
    {
        await QuarantineStaleOutboxAsync();
        var s = await StartAsync();
        await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId });
        await Act(s.Fl, s.Design, "accept");
        Assert.Equal("ON_HOLD", await StatusOf(await Act(s.Admin, s.Design, "hold", new { reason = "Waiting for the client's permit" })));
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Admin, s.Design, "resume")));
        Assert.Equal("CANCELLED", await StatusOf(await Act(s.Admin, s.Design, "cancel", new { reason = "Client withdrew the request" })));
        await RunDispatcherAsync();

        var client = Codes(await InboxAsync(s.Client)).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(["N-03", "N-16", "N-16", "N-17"], client);
        var fl = Codes(await InboxAsync(s.Fl)).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(["N-02", "N-16", "N-16", "N-17"], fl);
        // the acting admin is not told about their own hold, resume and cancel
        Assert.DoesNotContain("N-16", Codes(await InboxAsync(s.Admin)));
        Assert.DoesNotContain("N-17", Codes(await InboxAsync(s.Admin)));
    }

    [Fact]
    public async Task Decline_tells_the_admins_and_never_the_client_and_reassign_tells_the_previous_freelancer()
    {
        await QuarantineStaleOutboxAsync();
        var s = await StartAsync();
        var (fl2, fl2Id) = await UserAsync("FREELANCER", "EN", ["DESIGNER"], s.D);
        await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId });
        await Act(s.Fl, s.Design, "decline", new { reason = "Not enough capacity this month" });
        await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId });
        await Act(s.Fl, s.Design, "accept");
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Design, "reassign", new { freelancerId = fl2Id, reason = "The first designer is unavailable" })));
        await RunDispatcherAsync();

        Assert.Contains("N-04", Codes(await InboxAsync(s.Admin)));
        var client = Codes(await InboxAsync(s.Client));
        Assert.DoesNotContain("N-04", client);
        Assert.DoesNotContain("N-02", client);
        Assert.Contains("N-18", client);   // "the freelancer changed", without the new name
        var clientText = string.Concat((await InboxAsync(s.Client)).Select(i => i.GetProperty("body").GetString()));
        Assert.DoesNotContain(fl2Id.ToString("N")[^6..], clientText);   // the new freelancer's name is not shown until they accept
        Assert.Contains("N-18", Codes(await InboxAsync(s.Fl)));   // the previous freelancer
        Assert.Equal(["N-02"], Codes(await InboxAsync(fl2)));
    }

    [Fact]
    public async Task A_chat_message_notifies_the_other_participants_with_a_push_to_the_client_only()
    {
        await QuarantineStaleOutboxAsync();
        var s = await StartAsync();
        await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId });
        await Act(s.Fl, s.Design, "accept");
        await RunDispatcherAsync();
        var token = $"qa-p7m1-token-{Guid.NewGuid():N}";
        await s.Client.PostAsJsonAsync("/api/v1/me/devices", new { token, platform = "ios" });

        Assert.Equal(HttpStatusCode.Created, (await s.Fl.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = "Hello from the designer" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = "Hello from the client" })).StatusCode);
        await RunDispatcherAsync();

        Assert.Equal(1, (await InboxAsync(s.Client)).Count(i => i.GetProperty("eventCode").GetString() == "N-19"));
        Assert.Equal(1, (await InboxAsync(s.Fl)).Count(i => i.GetProperty("eventCode").GetString() == "N-19"));
        Assert.DoesNotContain("N-19", Codes(await InboxAsync(s.Admin)));
        var push = Assert.Single(factory.Pushes, p => p.Token == token && p.EventCode == "N-19");
        Assert.Equal(s.Project, push.Data["projectId"]);
        Assert.False(push.Data.ContainsKey("body"));
        Assert.Equal(0, await CountAsync("select count(*) from app.notification_dispatches where channel = 'PUSH' and recipient_user_id = @id", ("id", s.FlId)));
    }

    // ---------- preferences ----------

    [Fact]
    public async Task Preferences_default_on_and_the_reminder_email_opt_out_is_honoured()
    {
        await QuarantineStaleOutboxAsync();
        var s = await StartAsync(submit: false);
        var prefs = await J(await s.Fl.GetAsync("/api/v1/me/notification-preferences"));
        Assert.Equal(["CHAT_MESSAGES", "REMINDERS"], prefs.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("category").GetString()!).ToArray());
        Assert.All(prefs.GetProperty("items").EnumerateArray(), i => Assert.True(i.GetProperty("enabled").GetBoolean()));

        var off = await s.Fl.PutAsJsonAsync("/api/v1/me/notification-preferences", new { items = new[] { new { category = "REMINDERS", channel = "EMAIL", enabled = false } } });
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        Assert.False((await J(off)).GetProperty("items").EnumerateArray().Single(i => i.GetProperty("category").GetString() == "REMINDERS").GetProperty("enabled").GetBoolean());

        await InsertOutboxAsync("N-21", s, "OFFER_48H");
        await RunDispatcherAsync();
        Assert.Equal(1, await CountAsync("select count(*) from app.notification_dispatches where channel = 'EMAIL' and status = 'SKIPPED' and recipient_user_id = @id", ("id", s.FlId)));
        Assert.Contains("N-21", Codes(await InboxAsync(s.Fl)));   // the in-app notification stays; only the email is off
        Assert.Null(factory.LastEmail(EmailOf(s.FlId), "notif.N-21"));

        await s.Fl.PutAsJsonAsync("/api/v1/me/notification-preferences", new { items = new[] { new { category = "REMINDERS", channel = "EMAIL", enabled = true } } });
        await InsertOutboxAsync("N-21", s, "OFFER_48H");
        await RunDispatcherAsync();
        Assert.NotNull(factory.LastEmail(EmailOf(s.FlId), "notif.N-21"));
    }

    [Fact]
    public async Task Workflow_categories_and_other_channels_cannot_be_turned_off()
    {
        var (c, _) = await UserAsync("CLIENT");
        foreach (var body in new object[]
        {
            new { items = new[] { new { category = "WORKFLOW", channel = "EMAIL", enabled = false } } },
            new { items = new[] { new { category = "CHAT_MESSAGES", channel = "PUSH", enabled = false } } },
            new { items = new[] { new { category = "N-03", channel = "EMAIL", enabled = false } } },
        })
        {
            var r = await c.PutAsJsonAsync("/api/v1/me/notification-preferences", body);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal("validation_failed", (await J(r)).GetProperty("code").GetString());
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/v1/me/notification-preferences", new { })).StatusCode);
    }

    private async Task InsertOutboxAsync(string eventCode, Scenario s, string variant)
        => await ExecAsync("insert into app.outbox_messages (id, event_code, aggregate_type, aggregate_id, payload) values (@id, @code, 'PROJECT_SERVICE', @agg, @payload::jsonb)",
            ("id", Guid.CreateVersion7()), ("code", eventCode), ("agg", Guid.Parse(s.Design)),
            ("payload", JsonSerializer.Serialize(new Dictionary<string, string> { ["variant"] = variant, ["projectId"] = s.Project, ["serviceId"] = s.Design, ["freelancerAfter"] = s.FlId.ToString() })));

    // ---------- inbox endpoints and authorization ----------

    [Fact]
    public async Task The_inbox_counts_marks_read_and_never_shows_or_changes_another_users_notifications()
    {
        await QuarantineStaleOutboxAsync();
        var s = await StartAsync();
        await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId });
        await Act(s.Fl, s.Design, "accept");
        await RunDispatcherAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/v1/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsync("/api/v1/notifications/read-all", null)).StatusCode);

        Assert.Equal(1, (await J(await s.Client.GetAsync("/api/v1/notifications/unread-count"))).GetProperty("unread").GetInt32());
        var mine = (await InboxAsync(s.Client)).Single();
        Assert.False(mine.GetProperty("isRead").GetBoolean());
        var foreign = (await InboxAsync(s.Fl)).Single().GetProperty("id").GetString();

        // somebody else's id looks like a missing one and changes nothing
        var denied = await s.Client.PostAsync($"/api/v1/notifications/{foreign}/read", null);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        Assert.Equal(1, (await J(await s.Fl.GetAsync("/api/v1/notifications/unread-count"))).GetProperty("unread").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.PostAsync($"/api/v1/notifications/{Guid.NewGuid()}/read", null)).StatusCode);

        var read = await J(await s.Client.PostAsync($"/api/v1/notifications/{mine.GetProperty("id").GetString()}/read", null));
        Assert.Equal(1, read.GetProperty("marked").GetInt32());
        Assert.Equal(0, read.GetProperty("unread").GetInt32());
        Assert.True((await InboxAsync(s.Client)).Single().GetProperty("isRead").GetBoolean());
        Assert.Empty(await InboxAsync(s.Client, "?unreadOnly=true"));

        var all = await J(await s.Admin.PostAsync("/api/v1/notifications/read-all", null));
        Assert.True(all.GetProperty("marked").GetInt32() >= 2);
        Assert.Equal(0, (await J(await s.Admin.GetAsync("/api/v1/notifications/unread-count"))).GetProperty("unread").GetInt32());
        Assert.Equal(1, (await J(await s.Fl.GetAsync("/api/v1/notifications/unread-count"))).GetProperty("unread").GetInt32());   // the admin's read-all did not touch the freelancer

        var page = await J(await s.Admin.GetAsync("/api/v1/notifications?page=1&pageSize=1"));
        Assert.Equal(1, page.GetProperty("items").GetArrayLength());
        Assert.Equal(1, page.GetProperty("pageSize").GetInt32());
        Assert.True(page.GetProperty("total").GetInt32() >= 2);
        var times = (await InboxAsync(s.Admin)).Select(i => i.GetProperty("createdAt").GetDateTimeOffset()).ToList();
        Assert.Equal(times.OrderByDescending(t => t), times);   // newest first
    }

    // ---------- device tokens ----------

    [Fact]
    public async Task Device_tokens_are_for_clients_validated_unique_and_removable()
    {
        var (client, clientId) = await UserAsync("CLIENT");
        var (client2, client2Id) = await UserAsync("CLIENT");
        var (fl, _) = await UserAsync("FREELANCER", "EN", ["DESIGNER"]);
        var (admin, _) = await UserAsync("ADMIN");
        var token = $"qa-p7m1-token-{Guid.NewGuid():N}";

        Assert.Equal(HttpStatusCode.Forbidden, (await fl.PostAsJsonAsync("/api/v1/me/devices", new { token, platform = "android" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync("/api/v1/me/devices", new { token, platform = "android" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsJsonAsync("/api/v1/me/devices", new { token, platform = "android" })).StatusCode);
        foreach (var bad in new object[] { new { token = "", platform = "android" }, new { token, platform = "web" }, new { token = new string('x', 513), platform = "ios" }, new { token, platform = "ios", appVersion = new string('1', 33) } })
        {
            var r = await client.PostAsJsonAsync("/api/v1/me/devices", bad);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal("validation_failed", (await J(r)).GetProperty("code").GetString());
        }

        var ok = await client.PostAsJsonAsync("/api/v1/me/devices", new { token, platform = "IOS", appVersion = "2.1.0" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("IOS", (await J(ok)).GetProperty("platform").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/me/devices", new { token, platform = "ios" })).StatusCode);   // same token again: refreshed, not duplicated
        Assert.Equal(1, await CountAsync("select count(*) from app.user_devices where push_token = @t", ("t", token)));

        // a token is unique: it moves to the last client who registered it
        Assert.Equal(HttpStatusCode.OK, (await client2.PostAsJsonAsync("/api/v1/me/devices", new { token, platform = "ios" })).StatusCode);
        Assert.Equal(1, await CountAsync("select count(*) from app.user_devices where push_token = @t and user_id = @u", ("t", token), ("u", client2Id)));
        Assert.Equal(0, await CountAsync("select count(*) from app.user_devices where user_id = @u", ("u", clientId)));

        // removing somebody else's token changes nothing; removing your own deletes it
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/me/devices/{token}")).StatusCode);
        Assert.Equal(1, await CountAsync("select count(*) from app.user_devices where push_token = @t", ("t", token)));
        Assert.Equal(HttpStatusCode.NoContent, (await client2.DeleteAsync($"/api/v1/me/devices/{token}")).StatusCode);
        Assert.Equal(0, await CountAsync("select count(*) from app.user_devices where push_token = @t", ("t", token)));
        Assert.Equal(HttpStatusCode.Forbidden, (await fl.DeleteAsync($"/api/v1/me/devices/{token}")).StatusCode);
    }

    // ---------- t4: reminder and digest jobs ----------

    /// <summary>Marks the outbox rows of every other project as handled, so the dispatcher never notifies the real dev admin about leftovers.</summary>
    private Task QuarantineOthersAsync(string projectId)
        => ExecAsync("update app.outbox_messages set status = 'PROCESSED', processed_at = now() where status in ('PENDING','FAILED','PROCESSING') and event_code like 'N-%' and coalesce(payload->>'projectId', '') <> @p", ("p", projectId));

    private async Task<(int Offers, int Clients)> RunRemindersAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var jobs = scope.ServiceProvider.GetRequiredService<ReminderJobs>();
        return (await jobs.RemindPendingOffersAsync(CancellationToken.None), await jobs.RemindInactiveClientsAsync(CancellationToken.None));
    }

    private Task<long> RemindersOfAsync(Scenario s, string variant)
        => CountAsync("select count(*) from app.outbox_messages where event_code = 'N-21' and payload->>'variant' = @v and aggregate_id = @id", ("v", variant), ("id", Guid.Parse(s.Design)));

    private Task AgeServiceAsync(Scenario s, string interval)
        => ExecAsync($"update app.project_services set status_changed_at = now() - interval '{interval}' where id = @id", ("id", Guid.Parse(s.Design)));

    [Fact]
    public async Task The_offer_reminder_fires_after_48_hours_once_per_window_and_goes_to_the_freelancer_and_admins()
    {
        await QuarantineStaleOutboxAsync();
        var s = await StartAsync();
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId })));

        await RunRemindersAsync();
        Assert.Equal(0, await RemindersOfAsync(s, "OFFER_48H"));   // just offered
        await AgeServiceAsync(s, "47 hours");
        await RunRemindersAsync();
        Assert.Equal(0, await RemindersOfAsync(s, "OFFER_48H"));   // not yet 48 h
        await AgeServiceAsync(s, "49 hours");
        await RunRemindersAsync();
        Assert.Equal(1, await RemindersOfAsync(s, "OFFER_48H"));
        await RunRemindersAsync();
        await RunRemindersAsync();
        Assert.Equal(1, await RemindersOfAsync(s, "OFFER_48H"));   // no repeat inside the window

        await QuarantineOthersAsync(s.Project);
        await RunDispatcherAsync();
        var fl = (await InboxAsync(s.Fl)).Single(i => i.GetProperty("eventCode").GetString() == "N-21");
        Assert.Equal("Offer waiting for an answer", fl.GetProperty("title").GetString());
        Assert.Contains("N-21", Codes(await InboxAsync(s.Admin)));
        Assert.DoesNotContain("N-21", Codes(await InboxAsync(s.Client)));
        Assert.NotNull(factory.LastEmail(EmailOf(s.FlId), "notif.N-21"));

        // the next window: the reminder is raised again
        await ExecAsync("update app.outbox_messages set occurred_at = now() - interval '49 hours' where event_code = 'N-21' and aggregate_id = @id", ("id", Guid.Parse(s.Design)));
        await RunRemindersAsync();
        Assert.Equal(2, await RemindersOfAsync(s, "OFFER_48H"));
    }

    [Fact]
    public async Task The_client_reminder_fires_after_3_days_of_waiting_once_per_window_and_goes_to_the_client_and_admins()
    {
        await QuarantineStaleOutboxAsync();
        var s = await StartAsync();
        await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId });
        await Act(s.Fl, s.Design, "accept");
        Assert.Equal("AWAITING_CLIENT", await StatusOf(await Act(s.Fl, s.Design, "ask", new { question = "Which wall colour do you prefer?" })));

        await AgeServiceAsync(s, "71 hours");
        await RunRemindersAsync();
        Assert.Equal(0, await RemindersOfAsync(s, "CLIENT_3D"));
        await AgeServiceAsync(s, "73 hours");
        await RunRemindersAsync();
        await RunRemindersAsync();
        Assert.Equal(1, await RemindersOfAsync(s, "CLIENT_3D"));
        Assert.Equal(0, await RemindersOfAsync(s, "OFFER_48H"));   // not an offer

        await QuarantineOthersAsync(s.Project);
        await RunDispatcherAsync();
        Assert.Contains("N-21", Codes(await InboxAsync(s.Client)));
        Assert.Contains("N-21", Codes(await InboxAsync(s.Admin)));
        Assert.DoesNotContain("N-21", Codes(await InboxAsync(s.Fl)));
        Assert.NotNull(factory.LastEmail(EmailOf(s.ClientId), "notif.N-21"));
    }

    private int DigestsTo(Guid userId) => factory.Emails.Count(e => e.To == EmailOf(userId) && e.Template == "notif.N-19.digest");

    private async Task<int> RunDigestAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ReminderJobs>().SendChatDigestsAsync(CancellationToken.None);
    }

    private Task AgeMessagesAsync(Scenario s)
        => ExecAsync("""
            alter table app.chat_messages disable trigger trg_chat_messages_immutable;
            update app.chat_messages set created_at = now() - interval '2 hours' where conversation_id in (select id from app.conversations where project_id = @p);
            alter table app.chat_messages enable trigger trg_chat_messages_immutable;
            """, ("p", Guid.Parse(s.Project)));

    [Fact]
    public async Task The_chat_digest_groups_unread_messages_per_recipient_respects_the_opt_out_excludes_admins_and_does_not_repeat()
    {
        await QuarantineStaleOutboxAsync();
        var s = await StartAsync();
        await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId });
        await Act(s.Fl, s.Design, "accept");
        var url = $"/api/v1/projects/{s.Project}/messages";
        await s.Fl.PostAsJsonAsync(url, new { body = "first" });
        await s.Fl.PostAsJsonAsync(url, new { body = "second" });
        await s.Client.PostAsJsonAsync(url, new { body = "reply" });
        await s.Admin.PostAsJsonAsync(url, new { body = "admin note" });

        await RunDigestAsync();
        Assert.Equal(0, DigestsTo(s.ClientId));   // the messages are younger than 30 minutes
        await AgeMessagesAsync(s);
        await RunDigestAsync();

        Assert.Equal(1, DigestsTo(s.ClientId));   // one email, the freelancer's 2 + the admin's 1 message
        var mail = factory.Emails.Last(e => e.To == EmailOf(s.ClientId) && e.Template == "notif.N-19.digest");
        Assert.Contains("3 new message(s)", mail.Body);
        Assert.DoesNotContain("first", mail.Body);   // no message text in the email
        Assert.Equal(1, DigestsTo(s.FlId));   // the client's reply + the admin's note
        Assert.Contains("2 new message(s)", factory.Emails.Last(e => e.To == EmailOf(s.FlId) && e.Template == "notif.N-19.digest").Body);
        Assert.Equal(0, DigestsTo(s.AdminId));   // admins get no chat notifications

        await RunDigestAsync();
        Assert.Equal(1, DigestsTo(s.ClientId));   // no repeat
        Assert.Equal(1, DigestsTo(s.FlId));

        // the opt-out: the freelancer turns the chat email off; a new unread message gives no email, and turning it on later does not flood
        await s.Fl.PutAsJsonAsync("/api/v1/me/notification-preferences", new { items = new[] { new { category = "CHAT_MESSAGES", channel = "EMAIL", enabled = false } } });
        await s.Client.PostAsJsonAsync(url, new { body = "another" });
        await AgeMessagesAsync(s);
        await RunDigestAsync();
        Assert.Equal(1, DigestsTo(s.FlId));
        Assert.Equal(1, DigestsTo(s.ClientId));   // the sender gets nothing for their own message
        await s.Fl.PutAsJsonAsync("/api/v1/me/notification-preferences", new { items = new[] { new { category = "CHAT_MESSAGES", channel = "EMAIL", enabled = true } } });
        await RunDigestAsync();
        Assert.Equal(1, DigestsTo(s.FlId));

        // read messages are not digested
        await s.Fl.PostAsJsonAsync($"{url}/read", new { });
        await s.Fl.PostAsJsonAsync(url, new { body = "x" });
        await AgeMessagesAsync(s);
        await s.Client.PostAsJsonAsync($"{url}/read", new { });
        await RunDigestAsync();
        Assert.Equal(1, DigestsTo(s.ClientId));
    }

    private async Task<int> RunDigestAsync(TimeProvider clock)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var jobs = new ReminderJobs(sp.GetRequiredService<Platform.Persistence.AppDbContext>(), sp.GetRequiredService<Platform.SharedKernel.IEmailSender>(),
            sp.GetRequiredService<ReminderOptions>(), clock, sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ReminderJobs>>());
        return await jobs.SendChatDigestsAsync(CancellationToken.None);
    }

    [Fact]
    public async Task The_chat_digest_follows_the_schedule_window_of_a_fake_clock_and_sends_once()
    {
        await QuarantineStaleOutboxAsync();
        var s = await StartAsync();
        await Act(s.Admin, s.Design, "assign", new { freelancerId = s.FlId });
        await Act(s.Fl, s.Design, "accept");
        var url = $"/api/v1/projects/{s.Project}/messages";
        await s.Fl.PostAsJsonAsync(url, new { body = "first" });
        await s.Fl.PostAsJsonAsync(url, new { body = "second" });
        await s.Client.PostAsJsonAsync(url, new { body = "reply" });
        await s.Admin.PostAsJsonAsync(url, new { body = "admin note" });
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);   // "now" = just after the messages

        // inside the minimum age (30 minutes): nothing is sent
        clock.Advance(TimeSpan.FromMinutes(29));
        Assert.Equal(0, await RunDigestAsync(clock));
        Assert.Equal(0, DigestsTo(s.ClientId) + DigestsTo(s.FlId));

        // past the minimum age: one email per recipient (client: 3 messages, freelancer: 2), none for the admin
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(2, await RunDigestAsync(clock));
        Assert.Contains("3 new message(s)", factory.Emails.Last(e => e.To == EmailOf(s.ClientId) && e.Template == "notif.N-19.digest").Body);
        Assert.Contains("2 new message(s)", factory.Emails.Last(e => e.To == EmailOf(s.FlId) && e.Template == "notif.N-19.digest").Body);
        Assert.Equal(0, DigestsTo(s.AdminId));

        // sent once: later runs send nothing, even a week on... until the 7-day look-back has passed them anyway
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(0, await RunDigestAsync(clock));
        Assert.Equal(1, DigestsTo(s.ClientId));
        Assert.Equal(1, DigestsTo(s.FlId));

        // a new message is picked up only once it is 30 minutes old, and then only for the other participant
        await s.Client.PostAsJsonAsync(url, new { body = "later" });
        clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow.AddMinutes(10));   // a FakeTimeProvider cannot go back: a fresh one per phase
        Assert.Equal(0, await RunDigestAsync(clock));
        clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow.AddMinutes(31));
        Assert.Equal(1, await RunDigestAsync(clock));
        Assert.Equal(2, DigestsTo(s.FlId));
        Assert.Equal(1, DigestsTo(s.ClientId));

        // a message older than the look-back (7 days) is never digested
        await s.Fl.PostAsJsonAsync(url, new { body = "too late" });
        clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow.AddDays(8));
        Assert.Equal(0, await RunDigestAsync(clock));
        Assert.Equal(1, DigestsTo(s.ClientId));
    }

    [Theory]
    [InlineData(null, 1, 0)]
    [InlineData("Api", 1, 0)]
    [InlineData("Worker", 0, 1)]
    public void The_dispatcher_and_jobs_are_registered_only_in_the_selected_host(string? selected, int inApi, int inWorker)
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(selected is null ? [] : new Dictionary<string, string?> { ["Notifications:DispatcherHost"] = selected }).Build();
        static int Count(Microsoft.Extensions.Configuration.IConfiguration c, string host)
        {
            var services = new ServiceCollection();
            Platform.Modules.Notifications.NotificationHostExtensions.AddNotificationHost(services, c, host);
            return services.Count(d => d.ImplementationType == typeof(Platform.Modules.Notifications.NotificationHostedService));
        }

        Assert.Equal(inApi, Count(config, "Api"));
        Assert.Equal(inWorker, Count(config, "Worker"));
    }
}
