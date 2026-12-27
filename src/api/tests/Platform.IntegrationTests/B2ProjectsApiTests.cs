using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Modules.Identity.Application;
using Platform.SharedKernel;

namespace Platform.IntegrationTests;

/// <summary>B2 M1 t1: client projects, services, references, uploads and the language endpoint against dsr_dev. Test users are qa-p5m1-* and are removed afterwards.</summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class B2ProjectsApiTests(ApiFactory factory) : IAsyncLifetime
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
            alter table app.audit_log disable trigger trg_audit_log_append_only;
            create temp table p as select id from app.projects where client_id = any(@ids);
            delete from app.service_status_history where project_id in (select id from p);
            delete from app.audit_log where actor_user_id = any(@ids) or project_id in (select id from p);
            alter table app.service_status_history enable trigger trg_service_status_history_append_only;
            alter table app.audit_log enable trigger trg_audit_log_append_only;
            delete from app.project_references where project_id in (select id from p);
            update app.project_services set linked_design_service_id = null, status = 'CANCELLED', cancelled_at = now(), resume_status = null, awaiting_return_status = null where project_id in (select id from p);
            delete from app.project_services where project_id in (select id from p);
            delete from app.project_spaces where project_id in (select id from p);
            delete from app.project_styles where project_id in (select id from p);
            delete from app.projects where id in (select id from p);
            delete from app.files where uploaded_by = any(@ids);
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

    private async Task<HttpClient> UserAsync(string role)
    {
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var email = $"qa-p5m1-{id:N}@test.local";
        await using (var c = await OpenAsync())
        {
            await using var cmd = new NpgsqlCommand(
                "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, security_stamp, preferred_language) " +
                "values (@id, @id::text, @id::text, 'qa-p5m1', @e, @ne, true, 'x', 'EN'); insert into app.role_grants (id, user_id, role) values (@g, @id, @r)", c);
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("e", email);
            cmd.Parameters.AddWithValue("ne", email.ToUpperInvariant());
            cmd.Parameters.AddWithValue("g", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("r", role);
            await cmd.ExecuteNonQueryAsync();
        }

        var client = factory.CreateClient();
        var token = factory.Services.GetRequiredService<JwtTokenService>().CreateAccessToken(id, [char.ToUpperInvariant(role[0]) + role[1..].ToLowerInvariant()], "EN", role == "ADMIN" ? ["pwd", "mfa"] : ["pwd"]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<JsonElement> J(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string> Code(HttpResponseMessage r) => (await J(r)).GetProperty("code").GetString()!;

    private async Task<string> LookupIdAsync(HttpClient c, string type) => (await J(await c.GetAsync($"/api/v1/lookups/{type}")))[0].GetProperty("id").GetString()!;

    private async Task<string> CatalogIdAsync(HttpClient c, string code)
    {
        var all = await J(await c.GetAsync("/api/v1/catalog/services"));
        return all.EnumerateArray().First(s => s.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;
    }

    private async Task<object> FullBodyAsync(HttpClient c, string title = "Villa") => new
    {
        title,
        propertyTypeId = await LookupIdAsync(c, "property-types"),
        cityId = await LookupIdAsync(c, "cities"),
        totalAreaM2 = 250,
        requirements = "Modern living room",
        spaces = new[] { new { spaceTypeId = await LookupIdAsync(c, "space-types"), count = 2 } },
        styleIds = new[] { await LookupIdAsync(c, "styles") },
    };

    private async Task<string> NewProjectAsync(HttpClient c, string title = "Villa")
    {
        var r = await c.PostAsJsonAsync("/api/v1/projects", await FullBodyAsync(c, title));
        Assert.True(r.StatusCode == HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await J(r)).GetProperty("id").GetString()!;
    }

    private async Task<int> HistoryRowsAsync(string projectId, string? toStatus = null)
    {
        await using var c = await OpenAsync();
        await using var cmd = new NpgsqlCommand("select count(*) from app.service_status_history where project_id = @p and from_status is null and (@t::text is null or to_status = @t)", c);
        cmd.Parameters.AddWithValue("p", Guid.Parse(projectId));
        cmd.Parameters.AddWithValue("t", (object?)toStatus ?? DBNull.Value);
        return (int)(long)(await cmd.ExecuteScalarAsync())!;
    }

    private static MultipartFormDataContent Upload(string name, string type, byte[] bytes, string purpose = "project_reference")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        return new MultipartFormDataContent { { file, "file", name }, { new StringContent(purpose), "purpose" } };
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    [Fact]
    public async Task Draft_lifecycle_submit_writes_history_without_a_draft_row()
    {
        var client = await UserAsync("CLIENT");
        var id = await NewProjectAsync(client);
        var d = await CatalogIdAsync(client, "D-01");
        var i = await CatalogIdAsync(client, "I-02");

        var design = await client.PostAsJsonAsync($"/api/v1/projects/{id}/services", new { catalogServiceId = d });
        Assert.Equal(HttpStatusCode.Created, design.StatusCode);
        var designBody = await J(design);
        Assert.Equal("DRAFT", designBody.GetProperty("status").GetString());
        Assert.Equal(0, await HistoryRowsAsync(id));   // entering DRAFT writes no history row

        var impl = await client.PostAsJsonAsync($"/api/v1/projects/{id}/services", new { catalogServiceId = i, linkedDesignServiceId = designBody.GetProperty("id").GetString() });
        Assert.Equal(HttpStatusCode.Created, impl.StatusCode);
        Assert.EndsWith("-S02", (await J(impl)).GetProperty("reference").GetString());

        var submit = await client.PostAsync($"/api/v1/projects/{id}/submit", null);
        Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
        var detail = await J(submit);
        Assert.Equal("ACTIVE", detail.GetProperty("status").GetString());
        var statuses = detail.GetProperty("services").EnumerateArray().Select(s => s.GetProperty("status").GetString()).ToArray();
        Assert.Equal("SUBMITTED,WAITING_FOR_DESIGN", string.Join(',', statuses));
        Assert.Equal(1, await HistoryRowsAsync(id, "SUBMITTED"));
        Assert.Equal(1, await HistoryRowsAsync(id, "WAITING_FOR_DESIGN"));

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/projects/{id}/submit", null)).StatusCode);   // project_not_draft
        Assert.Equal("project_not_draft", await Code(await client.DeleteAsync($"/api/v1/projects/{id}")));
    }

    [Fact]
    public async Task Submit_lists_what_is_missing_and_a_draft_can_be_deleted()
    {
        var client = await UserAsync("CLIENT");
        var create = await client.PostAsJsonAsync("/api/v1/projects", new { title = "Only a title" });
        var id = (await J(create)).GetProperty("id").GetString()!;
        var submit = await client.PostAsync($"/api/v1/projects/{id}/submit", null);
        Assert.Equal(HttpStatusCode.BadRequest, submit.StatusCode);
        var errors = (await J(submit)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("cityId", out _));
        Assert.True(errors.TryGetProperty("services", out _));

        var impl = await client.PostAsJsonAsync($"/api/v1/projects/{id}/services", new { catalogServiceId = await CatalogIdAsync(client, "I-02") });
        Assert.Equal(HttpStatusCode.Created, impl.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/projects/{id}/services/{(await J(impl)).GetProperty("id").GetString()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/projects/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/projects/{id}")).StatusCode);
    }

    [Fact]
    public async Task Adding_a_service_to_an_active_project_submits_it_at_once()
    {
        var client = await UserAsync("CLIENT");
        var id = await NewProjectAsync(client);
        await client.PostAsJsonAsync($"/api/v1/projects/{id}/services", new { catalogServiceId = await CatalogIdAsync(client, "D-01") });
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/projects/{id}/submit", null)).StatusCode);

        var d2 = await CatalogIdAsync(client, "D-03");
        var add = await client.PostAsJsonAsync($"/api/v1/projects/{id}/services", new { catalogServiceId = d2 });
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);
        Assert.Equal("SUBMITTED", (await J(add)).GetProperty("status").GetString());
        Assert.Equal(2, await HistoryRowsAsync(id, "SUBMITTED"));
        Assert.Equal("service_already_requested", await Code(await client.PostAsJsonAsync($"/api/v1/projects/{id}/services", new { catalogServiceId = d2 })));
        Assert.Equal("design_link_invalid", await Code(await client.PostAsJsonAsync($"/api/v1/projects/{id}/services",
            new { catalogServiceId = await CatalogIdAsync(client, "I-03"), linkedDesignServiceId = Guid.NewGuid() })));
    }

    [Fact]
    public async Task Idempotency_key_replays_and_rejects_a_different_body()
    {
        var client = await UserAsync("CLIENT");
        var id = await NewProjectAsync(client);
        var key = Guid.NewGuid().ToString();
        HttpRequestMessage Req(string catalogId)
        {
            var m = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/projects/{id}/services") { Content = JsonContent.Create(new { catalogServiceId = catalogId }) };
            m.Headers.Add("Idempotency-Key", key);
            return m;
        }

        var d1 = await CatalogIdAsync(client, "D-01");
        var first = await client.SendAsync(Req(d1));
        var second = await client.SendAsync(Req(d1));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal((await J(first)).GetProperty("id").GetString(), (await J(second)).GetProperty("id").GetString());
        Assert.Equal("idempotency_key_reused", await Code(await client.SendAsync(Req(await CatalogIdAsync(client, "D-03")))));
    }

    [Fact]
    public async Task Ownership_and_roles_are_enforced()
    {
        var owner = await UserAsync("CLIENT");
        var other = await UserAsync("CLIENT");
        var id = await NewProjectAsync(owner);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/projects/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"/api/v1/projects/{id}", new { title = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/v1/projects/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/v1/projects/{id}/submit", null)).StatusCode);
        Assert.Empty((await J(await other.GetAsync("/api/v1/projects"))).GetProperty("items").EnumerateArray());
        Assert.Single((await J(await owner.GetAsync("/api/v1/projects?q=villa"))).GetProperty("items").EnumerateArray());

        foreach (var role in new[] { "FREELANCER", "ADMIN" })
        {
            var c = await UserAsync(role);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/v1/projects", new { title = "x" })).StatusCode);   // creating is for clients
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/projects")).StatusCode);   // role-shaped list (T2)
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/projects/{id}")).StatusCode);   // a draft is only for its client; not assigned
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task References_links_files_and_edit_rules()
    {
        var client = await UserAsync("CLIENT");
        var id = await NewProjectAsync(client);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/v1/projects/{id}/references", new { url = "https://example.com/board" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/projects/{id}/references", new { url = "http://example.com" })).StatusCode);

        var up = await client.PostAsync("/api/v1/files", Upload("room.png", "image/png", Png));
        Assert.Equal(HttpStatusCode.Created, up.StatusCode);
        var upJson = await J(up);
        var fileId = upJson.GetProperty("id").GetString();
        // P5M5-1: enum values follow the contract (upper case), like every other DTO
        Assert.Equal("CLEAN", upJson.GetProperty("scanStatus").GetString());
        Assert.Equal("PROJECT_REFERENCE", upJson.GetProperty("purpose").GetString());
        var reference = await client.PostAsJsonAsync($"/api/v1/projects/{id}/references", new { fileId });
        Assert.Equal(HttpStatusCode.Created, reference.StatusCode);
        // a file can be attached only once
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/v1/projects/{id}/references", new { fileId })).StatusCode);
        // the owner downloads it, another client cannot
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode);
        var other = await UserAsync("CLIENT");
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/files/{fileId}/content")).StatusCode);
        // signed link works without a token and is refused when tampered with
        var link = (await J(await client.GetAsync($"/api/v1/files/{fileId}/url"))).GetProperty("url").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync(link)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync(link[..^1] + (link[^1] == '0' ? '1' : '0'))).StatusCode);   // always changes the last character (a fixed "00" suffix matched the real signature 1 time in 256)
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync($"/api/v1/files/{fileId}/content")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/projects/{id}/references/{(await J(reference)).GetProperty("id").GetString()}")).StatusCode);

        // edit rules: PUT keeps working while ACTIVE and unlocked, then 409 once work started
        await client.PostAsJsonAsync($"/api/v1/projects/{id}/services", new { catalogServiceId = await CatalogIdAsync(client, "D-01") });
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/projects/{id}/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/projects/{id}", await FullBodyAsync(client, "Villa v2"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/v1/projects/{id}", new { title = "no fields" })).StatusCode);
        await using (var c = await OpenAsync())
        {
            await using var cmd = new NpgsqlCommand("update app.projects set work_started_at = now() where id = @p", c);
            cmd.Parameters.AddWithValue("p", Guid.Parse(id));
            await cmd.ExecuteNonQueryAsync();
        }

        Assert.Equal("project_edit_locked", await Code(await client.PutAsJsonAsync($"/api/v1/projects/{id}", await FullBodyAsync(client))));
        Assert.Equal("project_edit_locked", await Code(await client.PostAsJsonAsync($"/api/v1/projects/{id}/references", new { url = "https://example.com/x" })));
    }

    [Fact]
    public async Task Uploads_are_checked_and_scanned()
    {
        var client = await UserAsync("CLIENT");
        var eicar = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n" + Platform.Modules.Files.Application.DevStubMalwareScanner.Eicar);
        var infected = await client.PostAsync("/api/v1/files", Upload("a.pdf", "application/pdf", eicar));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, infected.StatusCode);
        Assert.Equal("file_infected", await Code(infected));
        Assert.Equal("file_type_not_allowed", await Code(await client.PostAsync("/api/v1/files", Upload("run.exe", "application/octet-stream", [1, 2, 3]))));
        Assert.Equal("file_type_not_allowed", await Code(await client.PostAsync("/api/v1/files", Upload("fake.png", "image/png", "MZ-not-an-image"u8.ToArray()))));
        Assert.Equal("validation_failed", await Code(await client.PostAsync("/api/v1/files", Upload("a.png", "image/png", Png, "bogus"))));
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync("/api/v1/files", Upload("ok.png", "image/png", Png))).StatusCode);
    }

    [Fact]
    public async Task Preferred_language_is_saved_to_the_account()
    {
        var client = await UserAsync("CLIENT");
        var patch = await client.PatchAsJsonAsync("/api/v1/me", new { preferredLanguage = "AR" });
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        Assert.Equal("AR", (await J(await client.GetAsync("/api/v1/me"))).GetProperty("preferredLanguage").GetString());
        Assert.Equal("validation_failed", await Code(await client.PatchAsJsonAsync("/api/v1/me", new { preferredLanguage = "ar" })));   // P5M5-4: exact AR/EN
        Assert.Equal("validation_failed", await Code(await client.PatchAsJsonAsync("/api/v1/me", new { fullName = "Only Name" })));      // preferredLanguage required
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync("/api/v1/me", new { preferredLanguage = "fr" })).StatusCode);
    }
}
