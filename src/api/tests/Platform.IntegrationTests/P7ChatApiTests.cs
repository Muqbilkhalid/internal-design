using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Application;

namespace Platform.IntegrationTests;

/// <summary>
/// p7 M1 t1: the project chat (FR-53..55) through the API on dsr_dev: access per role (DA-02), attachments and the scan, hide + audit,
/// unread counters, cursor paging and name hiding. Users are qa-p7m1-* and are removed afterwards.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class P7ChatApiTests(ApiFactory factory) : IAsyncLifetime
{
    private readonly List<Guid> _userIds = [];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var live in _live) { await live.DisposeAsync(); }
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
        var email = $"qa-p7m1-{id:N}@test.local";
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
            cmd.Parameters.AddWithValue("fn", $"qa-p7m1 {role} {id.ToString("N")[^6..]}");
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

    private static async Task<string> LookupIdAsync(HttpClient c, string type) => (await J(await c.GetAsync($"/api/v1/lookups/{type}")))[0].GetProperty("id").GetString()!;

    private sealed record Scenario(HttpClient Client, Guid ClientId, HttpClient Admin, Guid AdminId, HttpClient Fl, Guid FlId, string Project, string Design, string D);

    /// <summary>A client's project with one design service. <paramref name="submit"/> false leaves it a DRAFT.</summary>
    private async Task<Scenario> StartAsync(bool submit = true)
    {
        var (client, clientId) = await UserAsync("CLIENT");
        var (admin, adminId) = await UserAsync("ADMIN");
        var all = (await J(await client.GetAsync("/api/v1/catalog/services"))).EnumerateArray().ToList();
        var d = all.First(s => s.GetProperty("code").GetString()!.StartsWith("D-", StringComparison.Ordinal)).GetProperty("id").GetString()!;
        var (fl, flId) = await UserAsync("FREELANCER", ["DESIGNER"], d);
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

    private static async Task<JsonElement> SendAsync(HttpClient c, string project, string text)
    {
        var r = await c.PostAsJsonAsync($"/api/v1/projects/{project}/messages", new { body = text });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return await J(r);
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient c, string project, string query = "")
    {
        var r = await c.GetAsync($"/api/v1/projects/{project}/messages{query}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await J(r)).GetProperty("items").EnumerateArray().ToList();
    }

    private static MultipartFormDataContent Upload(string name, string type, byte[] bytes, string purpose = "chat_attachment")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        return new MultipartFormDataContent { { file, "file", name }, { new StringContent(purpose), "purpose" } };
    }

    private static async Task<string> UploadIdAsync(HttpClient c, string purpose = "chat_attachment")
    {
        var r = await c.PostAsync("/api/v1/files", Upload("room.png", "image/png", Png, purpose));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await J(r)).GetProperty("id").GetString()!;
    }

    // ---------- participants and access ----------

    [Fact]
    public async Task Client_freelancer_and_admin_talk_newest_first_with_sender_role_and_time()
    {
        var s = await AcceptedAsync(await StartAsync());
        var m1 = await SendAsync(s.Client, s.Project, "Hello from the client");
        await SendAsync(s.Fl, s.Project, "Hello from the designer");
        await SendAsync(s.Admin, s.Project, "Hello from the platform");

        foreach (var who in new[] { s.Client, s.Fl, s.Admin })
        {
            var items = await ListAsync(who, s.Project);
            Assert.Equal(["ADMIN", "FREELANCER", "CLIENT"], items.Select(i => i.GetProperty("senderRole").GetString()!).ToArray());
            Assert.Equal([3L, 2L, 1L], items.Select(i => i.GetProperty("seq").GetInt64()).ToArray());
            Assert.All(items, i => Assert.True(i.GetProperty("createdAt").GetDateTimeOffset() > DateTimeOffset.UtcNow.AddMinutes(-5)));
        }

        Assert.Equal(s.ClientId.ToString(), m1.GetProperty("senderId").GetString());
        Assert.False(m1.GetProperty("isHidden").GetBoolean());
    }

    [Fact]
    public async Task Non_participants_get_404_on_every_chat_endpoint_and_nobody_without_a_token_gets_in()
    {
        var s = await AcceptedAsync(await StartAsync());
        await SendAsync(s.Client, s.Project, "private talk");
        var (otherClient, _) = await UserAsync("CLIENT");
        var (otherFl, _) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        foreach (var stranger in new[] { otherClient, otherFl })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/projects/{s.Project}/messages")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = "hi" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages/read", new { })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync($"/api/v1/projects/{s.Project}/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.GetAsync($"/api/v1/projects/{Guid.NewGuid()}/messages")).StatusCode);
    }

    [Fact]
    public async Task A_draft_project_has_no_chat_for_anyone()
    {
        var s = await StartAsync(submit: false);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/v1/projects/{s.Project}/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = "hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.GetAsync($"/api/v1/projects/{s.Project}/messages")).StatusCode);
    }

    [Fact]
    public async Task An_offered_freelancer_joins_the_chat_but_the_client_does_not_see_their_name_until_they_accept()
    {
        var s = await OfferedAsync(await StartAsync());
        await SendAsync(s.Fl, s.Project, "I will take it");
        var before = (await ListAsync(s.Client, s.Project))[0];
        Assert.Equal("FREELANCER", before.GetProperty("senderRole").GetString());
        Assert.Equal(JsonValueKind.Null, before.GetProperty("senderName").ValueKind);
        Assert.Equal(JsonValueKind.String, (await ListAsync(s.Admin, s.Project))[0].GetProperty("senderName").ValueKind);
        Assert.Equal(JsonValueKind.String, (await ListAsync(s.Fl, s.Project))[0].GetProperty("senderName").ValueKind);   // their own name

        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Fl, s.Design, "accept")));
        Assert.Equal(JsonValueKind.String, (await ListAsync(s.Client, s.Project))[0].GetProperty("senderName").ValueKind);
    }

    [Fact]
    public async Task A_reassigned_freelancer_reads_only_what_was_said_while_assigned_and_cannot_write_DA_02()
    {
        var s = await AcceptedAsync(await StartAsync());
        await SendAsync(s.Client, s.Project, "before the change");
        await SendAsync(s.Fl, s.Project, "my note");
        var (fl2, fl2Id) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Design, "reassign", new { freelancerId = fl2Id, reason = "First designer left the platform" })));
        await Task.Delay(50);
        await SendAsync(s.Client, s.Project, "after the change");

        var old = await ListAsync(s.Fl, s.Project);
        Assert.Equal(["my note", "before the change"], old.Select(i => i.GetProperty("body").GetString()!).ToArray());
        var write = await s.Fl.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = "still here?" });
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
        Assert.Equal("chat_read_only", await Code(write));
        Assert.False((await J(await s.Fl.GetAsync($"/api/v1/projects/{s.Project}/messages"))).GetProperty("canWrite").GetBoolean());
        Assert.Empty((await J(await s.Fl.GetAsync("/api/v1/chats/unread"))).GetProperty("items").EnumerateArray());

        // the new freelancer sees everything, but not the name of the previous one (BR-27)
        var all = await ListAsync(fl2, s.Project);
        Assert.Equal(3, all.Count);
        Assert.Equal(JsonValueKind.Null, all.First(i => i.GetProperty("body").GetString() == "my note").GetProperty("senderName").ValueKind);
        Assert.Equal(JsonValueKind.String, all.First(i => i.GetProperty("body").GetString() == "after the change").GetProperty("senderName").ValueKind);   // the client's name
    }

    // ---------- validation and paging ----------

    [Fact]
    public async Task Messages_are_validated_and_paged_by_cursor()
    {
        var s = await AcceptedAsync(await StartAsync());
        string Url() => $"/api/v1/projects/{s.Project}/messages";
        var empty = await s.Client.PostAsJsonAsync(Url(), new { body = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal("body_or_attachment_required", await Code(empty));
        Assert.Equal("validation_failed", await Code(await s.Client.PostAsJsonAsync(Url(), new { body = new string('x', 4001) })));
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync(Url(), new { body = new string('x', 4000) })).StatusCode);
        Assert.Equal("validation_failed", await Code(await s.Client.PostAsJsonAsync(Url(), new { body = "hi", fileIds = Enumerable.Range(0, 11).Select(_ => Guid.NewGuid()).ToArray() })));
        Assert.Equal("validation_failed", await Code(await s.Client.GetAsync(Url() + "?limit=0")));
        Assert.Equal("validation_failed", await Code(await s.Client.GetAsync(Url() + "?limit=101")));

        for (var i = 2; i <= 5; i++) { await SendAsync(s.Client, s.Project, $"message {i}"); }
        var page1 = await J(await s.Client.GetAsync(Url() + "?limit=2"));
        Assert.Equal([5L, 4L], page1.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("seq").GetInt64()).ToArray());
        var cursor = page1.GetProperty("nextBefore").GetInt64();
        var page2 = await J(await s.Client.GetAsync(Url() + $"?limit=2&before={cursor}"));
        Assert.Equal([3L, 2L], page2.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("seq").GetInt64()).ToArray());
        var page3 = await J(await s.Client.GetAsync(Url() + $"?limit=2&before={page2.GetProperty("nextBefore").GetInt64()}"));
        Assert.Single(page3.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, page3.GetProperty("nextBefore").ValueKind);
    }

    [Fact]
    public async Task Concurrent_senders_get_distinct_consecutive_seq_numbers()
    {
        var s = await AcceptedAsync(await StartAsync());
        await SendAsync(s.Client, s.Project, "first");
        var tasks = Enumerable.Range(0, 8).Select(i => (i % 2 == 0 ? s.Client : s.Admin).PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = $"parallel {i}" })).ToList();
        await Task.WhenAll(tasks);
        Assert.All(tasks, t => Assert.Equal(HttpStatusCode.Created, t.Result.StatusCode));
        var seqs = (await ListAsync(s.Client, s.Project)).Select(i => i.GetProperty("seq").GetInt64()).OrderBy(x => x).ToArray();
        Assert.Equal(Enumerable.Range(1, 9).Select(x => (long)x).ToArray(), seqs);
    }

    // ---------- attachments ----------

    [Fact]
    public async Task Attachments_go_through_the_files_module_and_are_readable_by_participants_only()
    {
        var s = await AcceptedAsync(await StartAsync());
        var fileId = await UploadIdAsync(s.Client);
        var sent = await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = "see the plan", fileIds = new[] { fileId } });
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        var attachment = (await J(sent)).GetProperty("attachments")[0];
        Assert.Equal(fileId, attachment.GetProperty("fileId").GetString());
        Assert.Equal("room.png", attachment.GetProperty("name").GetString());

        Assert.Equal(HttpStatusCode.OK, (await s.Fl.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode);
        var (otherClient, _) = await UserAsync("CLIENT");
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode);

        // a file only fits one message
        Assert.Equal("validation_failed", await Code(await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { fileIds = new[] { fileId } })));
        // only the sender's own, chat_attachment files
        var foreign = await UploadIdAsync(s.Fl);
        Assert.Equal("validation_failed", await Code(await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { fileIds = new[] { foreign } })));
        var wrongPurpose = await UploadIdAsync(s.Client, "project_reference");
        Assert.Equal("validation_failed", await Code(await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { fileIds = new[] { wrongPurpose } })));
        // attachments only, no text, is fine
        var second = await UploadIdAsync(s.Client);
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { fileIds = new[] { second } })).StatusCode);
    }

    [Fact]
    public async Task A_file_that_is_not_scanned_clean_cannot_be_attached()
    {
        var s = await AcceptedAsync(await StartAsync());
        var infected = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n" + Platform.Modules.Files.Application.DevStubMalwareScanner.Eicar);
        Assert.Equal("file_infected", await Code(await s.Client.PostAsync("/api/v1/files", Upload("a.pdf", "application/pdf", infected))));   // the upload itself is refused

        foreach (var status in new[] { "PENDING_SCAN", "INFECTED" })
        {
            var id = await UploadIdAsync(s.Client);
            await using (var c = await OpenAsync())
            {
                await using var cmd = new NpgsqlCommand("update app.files set scan_status = @s where id = @id", c);
                cmd.Parameters.AddWithValue("s", status);
                cmd.Parameters.AddWithValue("id", Guid.Parse(id));
                await cmd.ExecuteNonQueryAsync();
            }

            var r = await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = "with file", fileIds = new[] { id } });
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal("validation_failed", await Code(r));
        }

        Assert.Empty(await ListAsync(s.Client, s.Project));   // nothing was saved
    }

    // ---------- hide ----------

    [Fact]
    public async Task An_admin_hides_a_message_with_a_reason_and_the_audit_row_is_written()
    {
        var s = await AcceptedAsync(await StartAsync());
        var fileId = await UploadIdAsync(s.Client);
        var sent = await J(await s.Client.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages", new { body = "abusive text", fileIds = new[] { fileId } }));
        var id = sent.GetProperty("id").GetString()!;

        Assert.Equal(HttpStatusCode.Forbidden, (await s.Client.PostAsJsonAsync($"/api/v1/admin/messages/{id}/hide", new { reason = "I do not like it" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Fl.PostAsJsonAsync($"/api/v1/admin/messages/{id}/hide", new { reason = "I do not like it" })).StatusCode);
        Assert.Equal("validation_failed", await Code(await s.Admin.PostAsJsonAsync($"/api/v1/admin/messages/{id}/hide", new { reason = "no" })));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.PostAsJsonAsync($"/api/v1/admin/messages/{Guid.NewGuid()}/hide", new { reason = "Abusive language" })).StatusCode);

        var hidden = await s.Admin.PostAsJsonAsync($"/api/v1/admin/messages/{id}/hide", new { reason = "Abusive language" });
        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        Assert.Equal("already_hidden", await Code(await s.Admin.PostAsJsonAsync($"/api/v1/admin/messages/{id}/hide", new { reason = "Abusive language" })));

        foreach (var who in new[] { s.Client, s.Fl })
        {
            var item = (await ListAsync(who, s.Project))[0];
            Assert.True(item.GetProperty("isHidden").GetBoolean());
            Assert.Equal(JsonValueKind.Null, item.GetProperty("body").ValueKind);
            Assert.Empty(item.GetProperty("attachments").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, item.GetProperty("hiddenReason").ValueKind);
            Assert.DoesNotContain("abusive text", item.GetRawText(), StringComparison.Ordinal);
        }

        var adminItem = (await ListAsync(s.Admin, s.Project))[0];
        Assert.True(adminItem.GetProperty("isHidden").GetBoolean());
        Assert.Equal("abusive text", adminItem.GetProperty("body").GetString());
        Assert.Equal("Abusive language", adminItem.GetProperty("hiddenReason").GetString());
        Assert.Single(adminItem.GetProperty("attachments").EnumerateArray());

        // the attachment of a hidden message: admins only
        Assert.Equal(HttpStatusCode.NotFound, (await s.Fl.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode);

        await using var c = await OpenAsync();
        await using var cmd = new NpgsqlCommand("select actor_user_id, reason, project_id, coalesce(old_values::text, ''), coalesce(new_values::text, '') from app.audit_log where entity_type = 'CHAT_MESSAGE' and entity_id = @id and action = 'CHAT_MESSAGE_HIDDEN'", c);
        cmd.Parameters.AddWithValue("id", Guid.Parse(id));
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(s.AdminId, reader.GetGuid(0));
        Assert.Equal("Abusive language", reader.GetString(1));
        Assert.Equal(Guid.Parse(s.Project), reader.GetGuid(2));
        Assert.DoesNotContain("abusive text", reader.GetString(3) + reader.GetString(4), StringComparison.Ordinal);
        Assert.False(await reader.ReadAsync());   // exactly one row
    }

    // ---------- unread ----------

    [Fact]
    public async Task Unread_counters_count_other_peoples_visible_messages_and_mark_read_never_moves_back()
    {
        var s = await AcceptedAsync(await StartAsync());
        var m1 = await SendAsync(s.Client, s.Project, "one");
        var m2 = await SendAsync(s.Client, s.Project, "two");
        var m3 = await SendAsync(s.Client, s.Project, "three");
        await SendAsync(s.Admin, s.Project, "from admin");

        Assert.Equal(1, (await J(await s.Client.GetAsync($"/api/v1/projects/{s.Project}/messages"))).GetProperty("unread").GetInt32());   // only the admin's message is unread for the client
        var flInbox = await J(await s.Fl.GetAsync("/api/v1/chats/unread"));
        Assert.Equal(4, flInbox.GetProperty("totalUnread").GetInt32());
        Assert.Equal(s.Project, flInbox.GetProperty("items")[0].GetProperty("projectId").GetString());

        var half = await J(await s.Fl.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages/read", new { messageId = m2.GetProperty("id").GetString() }));
        Assert.Equal(2, half.GetProperty("lastReadSeq").GetInt64());
        Assert.Equal(2, half.GetProperty("unread").GetInt32());
        var back = await J(await s.Fl.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages/read", new { messageId = m1.GetProperty("id").GetString() }));
        Assert.Equal(2, back.GetProperty("lastReadSeq").GetInt64());   // never moves back

        // a hidden message is not counted
        await s.Admin.PostAsJsonAsync($"/api/v1/admin/messages/{m3.GetProperty("id").GetString()}/hide", new { reason = "Abusive language" });
        Assert.Equal(1, (await J(await s.Fl.GetAsync("/api/v1/chats/unread"))).GetProperty("totalUnread").GetInt32());

        var all = await J(await s.Fl.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages/read", new { }));
        Assert.Equal(0, all.GetProperty("unread").GetInt32());
        Assert.Equal(0, (await J(await s.Fl.GetAsync("/api/v1/chats/unread"))).GetProperty("totalUnread").GetInt32());
        await SendAsync(s.Fl, s.Project, "my own message");
        Assert.Equal(0, (await J(await s.Fl.GetAsync("/api/v1/chats/unread"))).GetProperty("totalUnread").GetInt32());   // own messages do not count
        Assert.Equal("validation_failed", await Code(await s.Fl.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages/read", new { messageId = Guid.NewGuid() })));
    }

    // ---------- the hub (t2) ----------

    private sealed class Live(HubConnection connection) : IAsyncDisposable
    {
        public HubConnection Connection { get; } = connection;
        public List<JsonElement> Created { get; } = [];
        public List<JsonElement> Hidden { get; } = [];
        public List<JsonElement> Unread { get; } = [];

        public ValueTask DisposeAsync() => Connection.DisposeAsync();
    }

    private readonly List<Live> _live = [];

    private static string TokenOf(HttpClient http) => http.DefaultRequestHeaders.Authorization!.Parameter!;

    /// <summary>Connects through the test server; the token travels in the query string like it does for WebSockets (long polling here).</summary>
    private async Task<Live> ConnectAsync(string? token)
    {
        var handler = factory.Server.CreateHandler();
        var url = new Uri(factory.Server.BaseAddress, "hubs/realtime" + (token is null ? string.Empty : "?access_token=" + Uri.EscapeDataString(token)));
        var connection = new HubConnectionBuilder().WithUrl(url, o =>
        {
            o.HttpMessageHandlerFactory = _ => handler;
            o.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
        }).Build();
        var live = new Live(connection);
        connection.On<JsonElement>("messageCreated", live.Created.Add);
        connection.On<JsonElement>("messageHidden", live.Hidden.Add);
        connection.On<JsonElement>("unreadChanged", live.Unread.Add);
        _live.Add(live);
        await connection.StartAsync();
        return live;
    }

    private async Task<Live> JoinedAsync(HttpClient who, string project)
    {
        var live = await ConnectAsync(TokenOf(who));
        await live.Connection.InvokeAsync("JoinProject", Guid.Parse(project));
        return live;
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) { await Task.Delay(50); }
        Assert.True(condition(), "The expected event did not arrive within 5 seconds.");
    }

    [Fact]
    public async Task Only_participants_receive_the_message_live_and_strangers_cannot_join()
    {
        var s = await AcceptedAsync(await StartAsync());
        var (otherClient, _) = await UserAsync("CLIENT");
        var (otherFl, _) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        var client = await JoinedAsync(s.Client, s.Project);
        var fl = await JoinedAsync(s.Fl, s.Project);
        var admin = await JoinedAsync(s.Admin, s.Project);

        foreach (var stranger in new[] { otherClient, otherFl })
        {
            var live = await ConnectAsync(TokenOf(stranger));
            var ex = await Assert.ThrowsAsync<HubException>(() => live.Connection.InvokeAsync("JoinProject", Guid.Parse(s.Project)));
            Assert.Contains("not_found", ex.Message, StringComparison.Ordinal);
            _ = live;
        }

        var strangers = _live.Skip(3).ToList();
        var sent = await SendAsync(s.Client, s.Project, "hello live");
        await WaitAsync(() => client.Created.Count == 1 && fl.Created.Count == 1 && admin.Created.Count == 1);
        await Task.Delay(500);   // give a wrong delivery time to show up
        Assert.All(strangers, x => { Assert.Empty(x.Created); Assert.Empty(x.Unread); });

        foreach (var got in new[] { client, fl, admin })
        {
            Assert.Equal(sent.GetProperty("id").GetString(), got.Created[0].GetProperty("id").GetString());
            Assert.Equal("hello live", got.Created[0].GetProperty("body").GetString());
            Assert.Equal("CLIENT", got.Created[0].GetProperty("senderRole").GetString());
            Assert.Equal(s.Project, got.Created[0].GetProperty("projectId").GetString());
        }

        // the unread counter goes to the others, not to the sender
        await WaitAsync(() => fl.Unread.Count >= 1 && admin.Unread.Count >= 1);
        Assert.Equal(1, fl.Unread[^1].GetProperty("unread").GetInt32());
        Assert.Empty(client.Unread);

        // reading on one device updates the reader's badge
        await s.Fl.PostAsJsonAsync($"/api/v1/projects/{s.Project}/messages/read", new { });
        await WaitAsync(() => fl.Unread.Count >= 2 && fl.Unread[^1].GetProperty("unread").GetInt32() == 0);

        // the hub has no way to send
        await Assert.ThrowsAnyAsync<Exception>(() => fl.Connection.InvokeAsync("SendMessage", Guid.Parse(s.Project), "x"));
    }

    [Fact]
    public async Task Connections_without_a_valid_token_are_rejected_and_the_token_is_read_only_on_the_hub_path()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => ConnectAsync(null));
        await Assert.ThrowsAnyAsync<Exception>(() => ConnectAsync("not-a-token"));
        var s = await StartAsync();
        // the query-string token is not accepted on the REST API
        var rest = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await rest.GetAsync($"/api/v1/projects/{s.Project}/messages?access_token={TokenOf(s.Client)}")).StatusCode);
    }

    [Fact]
    public async Task A_hidden_message_is_pushed_shaped_for_each_viewer()
    {
        var s = await AcceptedAsync(await StartAsync());
        var client = await JoinedAsync(s.Client, s.Project);
        var fl = await JoinedAsync(s.Fl, s.Project);
        var admin = await JoinedAsync(s.Admin, s.Project);
        var sent = await SendAsync(s.Client, s.Project, "abusive text");
        await WaitAsync(() => client.Created.Count == 1 && fl.Created.Count == 1 && admin.Created.Count == 1);

        Assert.Equal(HttpStatusCode.OK, (await s.Admin.PostAsJsonAsync($"/api/v1/admin/messages/{sent.GetProperty("id").GetString()}/hide", new { reason = "Abusive language" })).StatusCode);
        await WaitAsync(() => client.Hidden.Count == 1 && fl.Hidden.Count == 1 && admin.Hidden.Count == 1);
        foreach (var got in new[] { client, fl })
        {
            Assert.True(got.Hidden[0].GetProperty("isHidden").GetBoolean());
            Assert.Equal(JsonValueKind.Null, got.Hidden[0].GetProperty("body").ValueKind);
            Assert.DoesNotContain("abusive text", got.Hidden[0].GetRawText(), StringComparison.Ordinal);
        }

        Assert.Equal("abusive text", admin.Hidden[0].GetProperty("body").GetString());
        Assert.Equal("Abusive language", admin.Hidden[0].GetProperty("hiddenReason").GetString());
    }

    [Fact]
    public async Task A_freelancer_whose_assignment_ended_stops_receiving_on_the_open_connection_and_cannot_join_again()
    {
        var s = await AcceptedAsync(await StartAsync());
        var oldFl = await JoinedAsync(s.Fl, s.Project);
        var (fl2, fl2Id) = await UserAsync("FREELANCER", ["DESIGNER"], s.D);
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(s.Admin, s.Design, "reassign", new { freelancerId = fl2Id, reason = "First designer left the platform" })));
        var newFl = await JoinedAsync(fl2, s.Project);
        var client = await JoinedAsync(s.Client, s.Project);

        await SendAsync(s.Client, s.Project, "after the reassignment");
        await WaitAsync(() => newFl.Created.Count == 1 && client.Created.Count == 1);
        await Task.Delay(500);
        Assert.Empty(oldFl.Created);   // still connected and still in the group, but no longer a recipient
        Assert.Empty(oldFl.Unread);
        var ex = await Assert.ThrowsAsync<HubException>(() => oldFl.Connection.InvokeAsync("JoinProject", Guid.Parse(s.Project)));
        Assert.Contains("chat_read_only", ex.Message, StringComparison.Ordinal);
    }
}
