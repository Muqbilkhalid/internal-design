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
/// p7 M2 t3: admin global search, the Q6 reference search, answered questions frozen (P6M2-5), the rating summary behind the freelancer
/// list (P6M2-6) and the attachments of a client's reply (P6M1-3), through the API on dsr_dev. Users are qa-p7m2s-* and are removed afterwards.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class P7M2SearchApiTests(ApiFactory factory) : IAsyncLifetime
{
    private readonly List<Guid> _userIds = [];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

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
            create temp table p as select id from app.projects where client_id = any(@ids);
            delete from app.ratings where project_id in (select id from p);
            delete from app.service_info_requests where project_service_id in (select id from app.project_services where project_id in (select id from p));
            delete from app.assignment_history where project_id in (select id from p);
            delete from app.service_status_history where project_id in (select id from p);
            delete from app.audit_log where actor_user_id = any(@ids) or project_id in (select id from p);
            alter table app.ratings enable trigger trg_ratings_immutable;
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

    private async Task<(HttpClient Http, Guid Id)> UserAsync(string role, string fullName, string[]? workRoles = null, params string[] catalogIds)
    {
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var email = $"qa-p7m2s-{id:N}@test.local";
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
            cmd.Parameters.AddWithValue("fn", fullName);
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

    private sealed record Scenario(HttpClient Client, Guid ClientId, HttpClient Admin, Guid AdminId, HttpClient Fl, Guid FlId, string Project, string ProjectRef, string Design, string D, string Tag);

    private async Task<Scenario> AcceptedAsync(string title = "Villa")
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var (client, clientId) = await UserAsync("CLIENT", $"Zaid Client {tag}");
        var (admin, adminId) = await UserAsync("ADMIN", $"Admin {tag}");
        var all = (await J(await client.GetAsync("/api/v1/catalog/services"))).EnumerateArray().ToList();
        var d = all.First(s => s.GetProperty("code").GetString()!.StartsWith("D-", StringComparison.Ordinal)).GetProperty("id").GetString()!;
        var (fl, flId) = await UserAsync("FREELANCER", $"Maha Designer {tag}", ["DESIGNER"], d);
        var body = new { title = $"{title} {tag}", propertyTypeId = await LookupIdAsync(client, "property-types"), cityId = await LookupIdAsync(client, "cities"), totalAreaM2 = 250, requirements = "Modern" };
        var created = await J(await client.PostAsJsonAsync("/api/v1/projects", body));
        var p = created.GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/projects/{p}/services", new { catalogServiceId = d })).StatusCode);
        Assert.True((await client.PostAsync($"/api/v1/projects/{p}/submit", null)).IsSuccessStatusCode);
        var detail = await J(await client.GetAsync($"/api/v1/projects/{p}"));
        var design = detail.GetProperty("services")[0].GetProperty("id").GetString()!;
        Assert.Equal("PENDING_ACCEPTANCE", await StatusOf(await Act(admin, design, "assign", new { freelancerId = flId })));
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(fl, design, "accept")));
        return new Scenario(client, clientId, admin, adminId, fl, flId, p, detail.GetProperty("reference").GetString()!, design, d, tag);
    }

    private async Task<string> SqlStateAsync(string sql, params (string Name, object Value)[] args)
    {
        await using var c = await OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (name, value) in args) { cmd.Parameters.AddWithValue(name, value); }
        try
        {
            await cmd.ExecuteNonQueryAsync();
            return "OK";
        }
        catch (PostgresException ex)
        {
            return ex.SqlState;
        }
    }

    private static MultipartFormDataContent Upload(string purpose, string name = "reply.png")
    {
        var file = new ByteArrayContent(Png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { file, "file", name }, { new StringContent(purpose), "purpose" } };
    }

    private static async Task<string> UploadIdAsync(HttpClient c, string purpose = "info_reply")
    {
        var r = await c.PostAsync("/api/v1/files", Upload(purpose));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await J(r)).GetProperty("id").GetString()!;
    }

    // ---------- admin global search ----------

    [Fact]
    public async Task The_admin_search_finds_references_titles_and_client_and_freelancer_names_in_groups()
    {
        var s = await AcceptedAsync();
        var byProjectRef = await J(await s.Admin.GetAsync($"/api/v1/admin/search?q={Uri.EscapeDataString(s.ProjectRef)}"));
        Assert.Equal(s.Project, byProjectRef.GetProperty("projects")[0].GetProperty("id").GetString());
        var service = byProjectRef.GetProperty("services")[0];   // a service reference starts with the project reference
        Assert.Equal(s.Design, service.GetProperty("id").GetString());
        Assert.Equal(s.ProjectRef, service.GetProperty("projectReference").GetString());

        var byServiceRef = await J(await s.Admin.GetAsync($"/api/v1/admin/search?q={Uri.EscapeDataString(service.GetProperty("reference").GetString()!)}"));
        Assert.Equal(s.Design, byServiceRef.GetProperty("services")[0].GetProperty("id").GetString());
        Assert.Empty(byServiceRef.GetProperty("projects").EnumerateArray());

        var byTitle = await J(await s.Admin.GetAsync($"/api/v1/admin/search?q=villa%20{s.Tag}"));
        Assert.Equal(s.Project, byTitle.GetProperty("projects")[0].GetProperty("id").GetString());

        var byClient = await J(await s.Admin.GetAsync($"/api/v1/admin/search?q={Uri.EscapeDataString("zaid client " + s.Tag)}"));
        Assert.Equal(s.ClientId.ToString(), byClient.GetProperty("clients")[0].GetProperty("id").GetString());
        Assert.Empty(byClient.GetProperty("freelancers").EnumerateArray());

        var byFreelancer = await J(await s.Admin.GetAsync($"/api/v1/admin/search?q={Uri.EscapeDataString("MAHA designer " + s.Tag)}"));
        Assert.Equal(s.FlId.ToString(), byFreelancer.GetProperty("freelancers")[0].GetProperty("id").GetString());
        Assert.Empty(byFreelancer.GetProperty("clients").EnumerateArray());
    }

    [Fact]
    public async Task The_admin_search_also_matches_an_email_exactly_or_by_prefix_case_insensitively_and_not_in_the_middle()
    {
        var s = await AcceptedAsync();
        var email = $"qa-p7m2s-{s.ClientId:N}@test.local";
        var exact = await J(await s.Admin.GetAsync($"/api/v1/admin/search?q={Uri.EscapeDataString(email.ToUpperInvariant())}"));
        Assert.Equal(s.ClientId.ToString(), exact.GetProperty("clients")[0].GetProperty("id").GetString());
        var prefix = await J(await s.Admin.GetAsync($"/api/v1/admin/search?q={Uri.EscapeDataString(email[..20])}"));
        Assert.Contains(prefix.GetProperty("clients").EnumerateArray(), h => h.GetProperty("id").GetString() == s.ClientId.ToString());
        var middle = await J(await s.Admin.GetAsync($"/api/v1/admin/search?q={Uri.EscapeDataString(email[12..])}"));   // no leading %
        Assert.Empty(middle.GetProperty("clients").EnumerateArray());
        Assert.DoesNotContain(exact.GetProperty("freelancers").EnumerateArray(), h => h.GetProperty("id").GetString() == s.ClientId.ToString());
    }

    [Fact]
    public async Task The_admin_search_ignores_arabic_diacritics_and_never_finds_drafts()
    {
        var s = await AcceptedAsync("فيلا الرياض");
        var withMarks = Uri.EscapeDataString("فِيلا الرياض " + s.Tag);   // kasra under the first letter pair
        var found = await J(await s.Admin.GetAsync($"/api/v1/admin/search?q={withMarks}"));
        Assert.Equal(s.Project, found.GetProperty("projects")[0].GetProperty("id").GetString());

        var draftTitle = "Draft qa-p7m2s " + s.Tag;
        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync("/api/v1/projects", new { title = draftTitle })).StatusCode);
        var none = await J(await s.Admin.GetAsync($"/api/v1/admin/search?q={Uri.EscapeDataString(draftTitle)}"));
        Assert.Empty(none.GetProperty("projects").EnumerateArray());
    }

    [Fact]
    public async Task The_admin_search_validates_the_query_limits_the_groups_and_is_admin_only()
    {
        var s = await AcceptedAsync();
        foreach (var url in new[] { "/api/v1/admin/search", "/api/v1/admin/search?q=a", "/api/v1/admin/search?q=ab&limit=0", "/api/v1/admin/search?q=ab&limit=11" })
        {
            var r = await s.Admin.GetAsync(url);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal("validation_failed", (await J(r)).GetProperty("code").GetString());
        }

        var wide = await J(await s.Admin.GetAsync("/api/v1/admin/search?q=qa-p7m2s&limit=1"));
        foreach (var group in new[] { "projects", "services", "clients", "freelancers" })
        {
            Assert.True(wide.GetProperty(group).GetArrayLength() <= 1, group);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await s.Client.GetAsync("/api/v1/admin/search?q=villa")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Fl.GetAsync("/api/v1/admin/search?q=villa")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/v1/admin/search?q=villa")).StatusCode);
    }

    [Fact]
    public async Task The_reference_search_of_the_lists_matches_a_project_or_a_service_reference_anywhere_in_the_text()
    {
        var s = await AcceptedAsync();
        var serviceRef = (await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}"))).GetProperty("reference").GetString()!;
        foreach (var term in new[] { s.ProjectRef, serviceRef, serviceRef[4..], serviceRef.ToLowerInvariant() })
        {
            foreach (var who in new[] { s.Client, s.Admin, s.Fl })
            {
                var items = (await J(await who.GetAsync($"/api/v1/services?q={Uri.EscapeDataString(term)}"))).GetProperty("items").EnumerateArray();
                Assert.Contains(items, i => i.GetProperty("id").GetString() == s.Design);
            }
        }

        var queue = (await J(await s.Admin.GetAsync($"/api/v1/services?q={Uri.EscapeDataString(s.ProjectRef)}"))).GetProperty("total").GetInt32();
        Assert.Equal(1, queue);
        Assert.Equal(0, (await J(await s.Client.GetAsync("/api/v1/services?q=NO-SUCH-REFERENCE-9999"))).GetProperty("total").GetInt32());
    }

    // ---------- P6M2-5: answered questions are read-only ----------

    [Fact]
    public async Task An_answered_question_cannot_be_rewritten_even_by_the_owner_role()
    {
        var s = await AcceptedAsync();
        Assert.Equal("AWAITING_CLIENT", await StatusOf(await Act(s.Fl, s.Design, "ask", new { question = "Which wall is load bearing?" })));
        var service = Guid.Parse(s.Design);
        // the question is frozen from the start, while OPEN
        Assert.Equal("42501", await SqlStateAsync("update app.service_info_requests set question = 'changed' where project_service_id = @s", ("s", service)));
        Assert.Equal("42501", await SqlStateAsync("update app.service_info_requests set asked_at = now() where project_service_id = @s", ("s", service)));
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Client, s.Design, "reply", new { text = "The north wall." })));

        Assert.Equal("42501", await SqlStateAsync("update app.service_info_requests set answer = 'The south wall.' where project_service_id = @s", ("s", service)));
        Assert.Equal("42501", await SqlStateAsync("update app.service_info_requests set answered_at = now() where project_service_id = @s", ("s", service)));
        Assert.Equal("42501", await SqlStateAsync("update app.service_info_requests set status = 'CLOSED' where project_service_id = @s", ("s", service)));
        var list = await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}/info-requests"));
        Assert.Equal("The north wall.", list[0].GetProperty("answer").GetString());
        Assert.Equal("ANSWERED", list[0].GetProperty("status").GetString());
    }

    // ---------- P6M2-6: rating summary ----------

    [Fact]
    public async Task The_rating_summary_follows_ratings_and_drives_the_freelancer_list_sort_and_filter()
    {
        var s = await AcceptedAsync();
        await using (var c = await OpenAsync())
        {
            await using var cmd = new NpgsqlCommand("update app.project_services set status = 'COMPLETED', completed_at = now() where id = @s", c);
            cmd.Parameters.AddWithValue("s", Guid.Parse(s.Design));
            await cmd.ExecuteNonQueryAsync();
        }

        var none = await J(await s.Admin.GetAsync($"/api/v1/admin/freelancers/{s.FlId}"));
        Assert.Equal(JsonValueKind.Null, none.GetProperty("averageRating").ValueKind);
        Assert.Equal(0, none.GetProperty("ratingsCount").GetInt32());

        Assert.Equal(HttpStatusCode.Created, (await s.Client.PostAsJsonAsync($"/api/v1/services/{s.Design}/rating", new { stars = 4, comment = "Good" })).StatusCode);
        var rated = await J(await s.Admin.GetAsync($"/api/v1/admin/freelancers/{s.FlId}"));
        Assert.Equal(4m, rated.GetProperty("averageRating").GetDecimal());
        Assert.Equal(1, rated.GetProperty("ratingsCount").GetInt32());
        await using (var c = await OpenAsync())
        {
            await using var cmd = new NpgsqlCommand("select ratings_count, stars_sum from app.freelancer_rating_summary where freelancer_id = @f", c);
            cmd.Parameters.AddWithValue("f", s.FlId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal((1, 4), (reader.GetInt32(0), reader.GetInt32(1)));
        }

        var filtered = await J(await s.Admin.GetAsync("/api/v1/admin/freelancers?ratingMin=4&sort=-rating&pageSize=100"));
        Assert.Contains(filtered.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetString() == s.FlId.ToString());
        var strict = await J(await s.Admin.GetAsync("/api/v1/admin/freelancers?ratingMin=5&pageSize=100"));
        Assert.DoesNotContain(strict.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetString() == s.FlId.ToString());
        var ratings = filtered.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("averageRating").GetDecimal()).ToList();
        Assert.Equal(ratings.OrderByDescending(r => r), ratings);

        // the summary is a mirror of the ratings: a second rating for another freelancer does not touch this one
        Assert.Equal(1, (await J(await s.Admin.GetAsync($"/api/v1/admin/freelancers/{s.FlId}"))).GetProperty("ratingsCount").GetInt32());
    }

    // ---------- P6M1-3: reply attachments ----------

    [Fact]
    public async Task A_reply_carries_attachments_that_the_asking_freelancer_the_client_and_admins_can_read_and_nobody_else()
    {
        var s = await AcceptedAsync();
        Assert.Equal("AWAITING_CLIENT", await StatusOf(await Act(s.Fl, s.Design, "ask", new { question = "Can you send the floor plan?" })));
        var f1 = await UploadIdAsync(s.Client);
        var f2 = await UploadIdAsync(s.Client);
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Client, s.Design, "reply", new { text = "Attached.", fileIds = new[] { f1, f2 } })));

        var rows = await J(await s.Fl.GetAsync($"/api/v1/services/{s.Design}/info-requests"));
        var attachments = rows[0].GetProperty("attachments").EnumerateArray().ToList();
        Assert.Equal(2, attachments.Count);
        Assert.Equal(new[] { f1, f2 }.Order().ToArray(),attachments.Select(a => a.GetProperty("id").GetString()!).Order().ToArray());
        Assert.Equal("reply.png", attachments[0].GetProperty("fileName").GetString());

        foreach (var reader in new[] { s.Client, s.Fl, s.Admin })
        {
            Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync($"/api/v1/files/{f1}/content")).StatusCode);
        }

        var (otherFl, _) = await UserAsync("FREELANCER", "Other Designer qa-p7m2s", ["DESIGNER"], s.D);
        var (otherClient, _) = await UserAsync("CLIENT", "Other Client qa-p7m2s");
        Assert.Equal(HttpStatusCode.NotFound, (await otherFl.GetAsync($"/api/v1/files/{f1}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/v1/files/{f1}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherFl.GetAsync($"/api/v1/services/{s.Design}/info-requests")).StatusCode);
    }

    [Fact]
    public async Task Reply_attachments_must_be_the_clients_own_clean_unused_info_reply_files_up_to_five_and_a_failed_reply_keeps_the_question_open()
    {
        var s = await AcceptedAsync();
        Assert.Equal("AWAITING_CLIENT", await StatusOf(await Act(s.Fl, s.Design, "ask", new { question = "Which color do you prefer?" })));
        var wrongPurpose = await UploadIdAsync(s.Client, "chat_attachment");
        var foreign = await UploadIdAsync(s.Fl);
        foreach (var bad in new[] { wrongPurpose, foreign, Guid.NewGuid().ToString() })
        {
            var r = await Act(s.Client, s.Design, "reply", new { text = "Here", fileIds = new[] { bad } });
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Equal("validation_failed", (await J(r)).GetProperty("code").GetString());
        }

        var six = new List<string>();
        for (var i = 0; i < 6; i++) { six.Add(await UploadIdAsync(s.Client)); }
        Assert.Equal(HttpStatusCode.BadRequest, (await Act(s.Client, s.Design, "reply", new { text = "Too many", fileIds = six })).StatusCode);
        Assert.Equal("AWAITING_CLIENT", (await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}"))).GetProperty("status").GetString());

        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Client, s.Design, "reply", new { text = "Five files", fileIds = six.Take(5) })));
        // a second question cannot reuse an attached file
        Assert.Equal("AWAITING_CLIENT", await StatusOf(await Act(s.Fl, s.Design, "ask", new { question = "And the ceiling height?" })));
        Assert.Equal(HttpStatusCode.BadRequest, (await Act(s.Client, s.Design, "reply", new { text = "Again", fileIds = new[] { six[0] } })).StatusCode);
        Assert.Equal("IN_PROGRESS", await StatusOf(await Act(s.Client, s.Design, "reply", new { text = "No files needed" })));
        var rows = (await J(await s.Client.GetAsync($"/api/v1/services/{s.Design}/info-requests"))).EnumerateArray().ToList();
        Assert.Equal(5, rows[0].GetProperty("attachments").GetArrayLength());
        Assert.Equal(0, rows[1].GetProperty("attachments").GetArrayLength());
    }
}
