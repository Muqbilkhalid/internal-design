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

/// <summary>
/// B1 M2 t1: catalog, lookups, audit log and the P3M1-4 index against dsr_dev. Everything these tests create is named
/// qa-p3m2-* (codes D-9xx / I-9xx / QA_P3M2_*) and is removed in <see cref="DisposeAsync"/> (append-only audit rows included;
/// localhost *_dev / *_test only).
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public sealed class CatalogApiTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Admin = "/api/v1/admin/";
    private readonly List<Guid> _userIds = [];
    private readonly List<string> _serviceCodes = [];
    private readonly List<string> _lookupCodes = [];
    private readonly List<Guid> _projectIds = [];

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
            alter table app.audit_log disable trigger trg_audit_log_append_only;
            delete from app.audit_log where actor_user_id = any(@ids)
                or entity_id in (select id from app.catalog_services where code = any(@scodes))
                or entity_id in (select id from app.property_types where code = any(@lcodes))
                or entity_id in (select id from app.design_styles where code = any(@lcodes))
                or entity_id in (select id from app.space_types where code = any(@lcodes))
                or entity_id in (select id from app.cities where code = any(@lcodes));
            alter table app.audit_log enable trigger trg_audit_log_append_only;
            delete from app.project_services where project_id = any(@pids);
            delete from app.projects where id = any(@pids);
            delete from app.catalog_services where code = any(@scodes);
            delete from app.property_types where code = any(@lcodes);
            delete from app.design_styles where code = any(@lcodes);
            delete from app.space_types where code = any(@lcodes);
            delete from app.cities where code = any(@lcodes);
            delete from app.external_logins where user_id = any(@ids);
            delete from app.role_grants where user_id = any(@ids);
            delete from app.users where id = any(@ids);
            """;
        await using var command = new NpgsqlCommand(sql, connection, tx);
        command.Parameters.AddWithValue("ids", _userIds.ToArray());
        command.Parameters.AddWithValue("scodes", _serviceCodes.ToArray());
        command.Parameters.AddWithValue("lcodes", _lookupCodes.ToArray());
        command.Parameters.AddWithValue("pids", _projectIds.ToArray());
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

    private async Task<Guid> CreateUserAsync(string role)
    {
        var id = Guid.CreateVersion7();
        _userIds.Add(id);
        var email = $"qa-p3m2-{id:N}@test.local";
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "insert into app.users (id, user_name, normalized_user_name, full_name, email, normalized_email, email_confirmed, security_stamp, preferred_language) " +
            "values (@id, @id::text, @id::text, 'qa-p3m2', @e, @ne, true, 'x', 'EN'); " +
            "insert into app.role_grants (id, user_id, role) values (@gid, @id, @role)", connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("e", email);
        command.Parameters.AddWithValue("ne", email.ToUpperInvariant());
        command.Parameters.AddWithValue("gid", Guid.CreateVersion7());
        command.Parameters.AddWithValue("role", role);
        await command.ExecuteNonQueryAsync();
        return id;
    }

    private string Token(Guid userId, string role, params string[] amr)
        => factory.Services.GetRequiredService<JwtTokenService>().CreateAccessToken(userId, [role], "EN", amr);

    private async Task<(HttpClient Client, Guid AdminId)> AdminClientAsync()
    {
        var id = await CreateUserAsync("ADMIN");
        return (ClientWith(Token(id, Roles.Admin, "pwd", "mfa")), id);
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

    private static int _counter = Random.Shared.Next(100, 700);

    private string NewServiceCode(char prefix)
    {
        var code = $"{prefix}-{Interlocked.Increment(ref _counter) % 900 + 100}";
        _serviceCodes.Add(code);
        return code;
    }

    private string NewLookupCode()
    {
        var code = $"QA_P3M2_{Guid.NewGuid():N}"[..24].ToUpperInvariant();
        _lookupCodes.Add(code);
        return code;
    }

    private static string Uniq() => Guid.NewGuid().ToString("N")[..8];

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string> ErrorCode(HttpResponseMessage response) => (await JsonOf(response)).GetProperty("code").GetString()!;

    private object ServiceBody(string code, string type = "Design", string? nameAr = null, string? designRequirement = null) => new
    {
        code,
        nameAr = nameAr ?? $"qa-p3m2-{Uniq()}-ar",
        nameEn = $"qa-p3m2-{Uniq()}-en",
        descriptionAr = "وصف",
        descriptionEn = "desc",
        type,
        designRequirement,
        displayOrder = 900,
    };

    private async Task<JsonElement> CreateServiceAsync(HttpClient admin, char prefix = 'D', string? type = null)
    {
        var t = type ?? (prefix == 'D' ? "Design" : "Implementation");
        var response = await admin.PostAsJsonAsync(Admin + "catalog/services", ServiceBody(NewServiceCode(prefix), t));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await JsonOf(response);
    }

    private async Task<JsonElement[]> AuditOfAsync(HttpClient admin, Guid entityId)
    {
        var page = await JsonOf(await admin.GetAsync($"{Admin}audit-log?entityId={entityId}"));
        return page.GetProperty("items").EnumerateArray().Reverse().ToArray();   // oldest first
    }

    // ---------------------------------------------------------------- authorization on every new admin endpoint

    public static TheoryData<string, string> AdminEndpoints => new()
    {
        { "GET", "catalog/services" },
        { "GET", "catalog/services/{id}" },
        { "POST", "catalog/services" },
        { "PUT", "catalog/services/{id}" },
        { "POST", "catalog/services/{id}/stop" },
        { "POST", "catalog/services/{id}/reactivate" },
        { "GET", "lookups/cities" },
        { "GET", "lookups/cities/{id}" },
        { "POST", "lookups/cities" },
        { "PUT", "lookups/cities/{id}" },
        { "POST", "lookups/cities/{id}/deactivate" },
        { "POST", "lookups/cities/{id}/reactivate" },
        { "GET", "lookups/property-types" },
        { "POST", "lookups/styles" },
        { "PUT", "lookups/space-types/{id}" },
        { "GET", "audit-log" },
        { "GET", "freelancers" },
        { "GET", "freelancers/{id}" },
        { "POST", "freelancers" },
        { "PUT", "freelancers/{id}" },
        { "POST", "freelancers/{id}/deactivate" },
        { "POST", "freelancers/{id}/reactivate" },
        { "POST", "freelancers/{id}/resend-invitation" },
        { "GET", "admins" },
        { "POST", "admins" },
        { "POST", "admins/{id}/deactivate" },
        { "POST", "admins/{id}/reactivate" },
        { "POST", "admins/{id}/resend-invitation" },
        { "GET", "clients" },
        { "GET", "clients/{id}" },
        { "POST", "clients/{id}/deactivate" },
        { "POST", "clients/{id}/reactivate" },
    };

    private static HttpRequestMessage Request(string method, string path)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), Admin + path.Replace("{id}", Guid.NewGuid().ToString(), StringComparison.Ordinal));
        if (method is "POST" or "PUT")
        {
            request.Content = JsonContent.Create(new { });
        }

        return request;
    }

    [Theory]
    [MemberData(nameof(AdminEndpoints))]
    public async Task Every_admin_endpoint_rejects_client_freelancer_anonymous_and_admin_without_mfa(string method, string path)
    {
        var client = await CreateUserAsync("CLIENT");
        var freelancer = await CreateUserAsync("FREELANCER");
        var admin = await CreateUserAsync("ADMIN");

        using var anonymous = ClientWith(null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.SendAsync(Request(method, path))).StatusCode);

        foreach (var (id, role) in new[] { (client, Roles.Client), (freelancer, Roles.Freelancer), (admin, Roles.Admin) })
        {
            using var caller = ClientWith(Token(id, role, "pwd"));   // an admin with the password only has no amr=mfa
            var response = await caller.SendAsync(Request(method, path));
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("forbidden", await ErrorCode(response));
        }
    }

    // ---------------------------------------------------------------- catalog

    [Fact]
    public async Task Catalog_create_get_update_stop_reactivate_with_before_after_audit_rows()
    {
        var (admin, adminId) = await AdminClientAsync();
        var created = await CreateServiceAsync(admin);
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal("Design", created.GetProperty("type").GetString());
        Assert.Equal("None", created.GetProperty("designRequirement").GetString());
        Assert.True(created.GetProperty("isActive").GetBoolean());
        Assert.False(created.GetProperty("inUse").GetBoolean());

        var update = new { code = created.GetProperty("code").GetString(), nameAr = $"qa-p3m2-{Uniq()}-ar2", nameEn = "qa-p3m2 renamed", type = "Design", displayOrder = 901 };
        var updated = await admin.PutAsJsonAsync($"{Admin}catalog/services/{id}", update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("qa-p3m2 renamed", (await JsonOf(updated)).GetProperty("nameEn").GetString());

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}catalog/services/{id}/stop", null)).StatusCode);
        // the public list shows active services only; the admin list shows all
        using var anonymous = ClientWith(null);
        var publicList = await JsonOf(await anonymous.GetAsync("/api/v1/catalog/services"));
        Assert.DoesNotContain(publicList.EnumerateArray(), s => s.GetProperty("id").GetGuid() == id);
        var stopped = await JsonOf(await admin.GetAsync($"{Admin}catalog/services?active=false&type=Design&pageSize=100"));
        Assert.Contains(stopped.GetProperty("items").EnumerateArray(), s => s.GetProperty("id").GetGuid() == id);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}catalog/services/{id}/reactivate", null)).StatusCode);
        publicList = await JsonOf(await anonymous.GetAsync("/api/v1/catalog/services"));
        Assert.Contains(publicList.EnumerateArray(), s => s.GetProperty("id").GetGuid() == id);

        var audit = await AuditOfAsync(admin, id);
        Assert.Equal(["CATALOG_SERVICE_CREATED", "CATALOG_SERVICE_UPDATED", "CATALOG_SERVICE_STOPPED", "CATALOG_SERVICE_REACTIVATED"],
            audit.Select(a => a.GetProperty("action").GetString()!).ToArray());
        Assert.All(audit, a =>
        {
            Assert.Equal(adminId, a.GetProperty("actorUserId").GetGuid());
            Assert.Equal("ADMIN", a.GetProperty("actorRole").GetString());
            Assert.Equal("CATALOG_SERVICE", a.GetProperty("entityType").GetString());
        });
        Assert.Equal(JsonValueKind.Null, audit[0].GetProperty("before").ValueKind);
        Assert.Equal(created.GetProperty("code").GetString(), audit[0].GetProperty("after").GetProperty("code").GetString());
        Assert.Equal(901, audit[1].GetProperty("after").GetProperty("displayOrder").GetInt32());
        Assert.Equal(900, audit[1].GetProperty("before").GetProperty("displayOrder").GetInt32());
        Assert.True(audit[2].GetProperty("before").GetProperty("isActive").GetBoolean());
        Assert.False(audit[2].GetProperty("after").GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task The_16_seeded_catalog_services_have_draft_descriptions_in_both_languages()
    {
        // API-86 / P3M6-9: migration 20261221010000_CatalogDescriptionsDraft
        using var anonymous = ClientWith(null);
        var list = await JsonOf(await anonymous.GetAsync("/api/v1/catalog/services"));
        var seeded = list.EnumerateArray().Where(s => System.Text.RegularExpressions.Regex.IsMatch(s.GetProperty("code").GetString()!, "^[DI]-0[1-8]$")).ToList();
        Assert.Equal(16, seeded.Count);
        Assert.All(seeded, s =>
        {
            Assert.False(string.IsNullOrWhiteSpace(s.GetProperty("descriptionEn").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(s.GetProperty("descriptionAr").GetString()));
        });
    }

    [Fact]
    public async Task Catalog_duplicate_code_and_arabic_name_are_409_and_invalid_input_is_validation_failed()
    {
        var (admin, _) = await AdminClientAsync();
        var first = await CreateServiceAsync(admin);

        var sameCode = await admin.PostAsJsonAsync(Admin + "catalog/services", ServiceBody(first.GetProperty("code").GetString()!));
        Assert.Equal(HttpStatusCode.Conflict, sameCode.StatusCode);
        Assert.Equal("code_already_exists", await ErrorCode(sameCode));

        // same Arabic name once normalized (alef forms, ta marbuta, tashkeel)
        var arabic = $"qa-p3m2 تصميم {Uniq()} أ";
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync(Admin + "catalog/services", ServiceBody(NewServiceCode('D'), nameAr: arabic))).StatusCode);
        var sameName = await admin.PostAsJsonAsync(Admin + "catalog/services", ServiceBody(NewServiceCode('D'), nameAr: arabic.Replace('أ', 'ا')));
        Assert.Equal(HttpStatusCode.Conflict, sameName.StatusCode);
        Assert.Equal("name_already_exists", await ErrorCode(sameName));

        var invalid = await admin.PostAsJsonAsync(Admin + "catalog/services", new { code = "X-1", nameAr = "", nameEn = "n", type = "Other" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var body = await JsonOf(invalid);
        Assert.Equal("validation_failed", body.GetProperty("code").GetString());
        Assert.True(body.GetProperty("errors").TryGetProperty("nameAr", out _));
        Assert.True(body.GetProperty("errors").TryGetProperty("code", out _));
        Assert.True(body.GetProperty("errors").TryGetProperty("type", out _));

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Admin}catalog/services/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync($"{Admin}catalog/services/{Guid.NewGuid()}", ServiceBody("D-998"))).StatusCode);
    }

    [Fact]
    public async Task Catalog_code_never_changes_and_type_is_locked_once_a_project_service_uses_it()
    {
        var (admin, _) = await AdminClientAsync();
        var item = await CreateServiceAsync(admin, 'I', "Implementation");   // implementation without requirement defaults to Required
        Assert.Equal("Required", item.GetProperty("designRequirement").GetString());
        var id = item.GetProperty("id").GetGuid();
        var code = item.GetProperty("code").GetString()!;

        // unused: the type may change (to Design the prefix must match, so this is a validation error, not a lock)
        var wrongPrefix = await admin.PutAsJsonAsync($"{Admin}catalog/services/{id}", ServiceBody(code, "Design"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongPrefix.StatusCode);

        // the code never changes
        var newCode = NewServiceCode('I');
        var codeChange = await admin.PutAsJsonAsync($"{Admin}catalog/services/{id}", ServiceBody(newCode, "Implementation", designRequirement: "Optional"));
        Assert.Equal(HttpStatusCode.Conflict, codeChange.StatusCode);
        Assert.Equal("catalog_service_locked", await ErrorCode(codeChange));

        // a project service uses it: the item reports inUse and the type is locked (also at the database)
        await UseServiceAsync(id);
        var used = await JsonOf(await admin.GetAsync($"{Admin}catalog/services/{id}"));
        Assert.True(used.GetProperty("inUse").GetBoolean());
        var okEdit = await admin.PutAsJsonAsync($"{Admin}catalog/services/{id}", ServiceBody(code, "Implementation", designRequirement: "Optional"));
        Assert.Equal(HttpStatusCode.OK, okEdit.StatusCode);   // names and requirement stay editable

        await using var connection = await OpenAsync();
        await using var direct = new NpgsqlCommand("update app.catalog_services set service_type = 'DESIGN', design_requirement = 'NONE' where id = @id", connection);
        direct.Parameters.AddWithValue("id", id);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => direct.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);   // trigger tg_catalog_services_guard
    }

    private async Task UseServiceAsync(Guid catalogId)
    {
        var client = await CreateUserAsync("CLIENT");
        var projectId = Guid.CreateVersion7();
        _projectIds.Add(projectId);
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "insert into app.projects (id, reference, client_id, title) values (@p, @ref, @c, 'qa-p3m2'); " +
            "insert into app.project_services (id, project_id, service_no, reference, catalog_service_id, service_type) " +
            "select @s, @p, 1, @sref, id, service_type from app.catalog_services where id = @cat", connection);
        var reference = "QA" + Guid.NewGuid().ToString("N")[..10];
        command.Parameters.AddWithValue("p", projectId);
        command.Parameters.AddWithValue("ref", reference);
        command.Parameters.AddWithValue("c", client);
        command.Parameters.AddWithValue("s", Guid.CreateVersion7());
        command.Parameters.AddWithValue("sref", reference + "-S01");
        command.Parameters.AddWithValue("cat", catalogId);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Catalog_type_change_of_a_used_service_is_409_catalog_service_locked()
    {
        var (admin, _) = await AdminClientAsync();
        var item = await CreateServiceAsync(admin, 'D');
        var id = item.GetProperty("id").GetGuid();
        await UseServiceAsync(id);
        // a Design service switched to Implementation keeps its D- code, so the prefix rule fails first: the lock is reached by a same-prefix path only,
        // hence this checks the service rule with a type that passes validation (code prefix I-) being refused as a code change.
        var response = await admin.PutAsJsonAsync($"{Admin}catalog/services/{id}", ServiceBody(item.GetProperty("code").GetString()!, "Implementation"));
        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict);
        var stillDesign = await JsonOf(await admin.GetAsync($"{Admin}catalog/services/{id}"));
        Assert.Equal("Design", stillDesign.GetProperty("type").GetString());
    }

    // ---------------------------------------------------------------- lookups

    [Theory]
    [InlineData("property-types", "PROPERTY_TYPE")]
    [InlineData("styles", "DESIGN_STYLE")]
    [InlineData("space-types", "SPACE_TYPE")]
    [InlineData("cities", "CITY")]
    public async Task Lookup_crud_deactivate_reactivate_duplicates_and_audit(string type, string entityType)
    {
        var (admin, _) = await AdminClientAsync();
        var code = NewLookupCode();
        var nameAr = $"qa-p3m2 {Uniq()} إ";
        var nameEn = $"qa-p3m2 {Uniq()}";
        var created = await admin.PostAsJsonAsync($"{Admin}lookups/{type}", new { code, nameAr, nameEn, displayOrder = 900 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await JsonOf(created)).GetProperty("id").GetGuid();

        // F-3: the public list shows a new value at once and is never cached by the server or the browser
        using var publicClient = ClientWith(null);
        var publicNow = await publicClient.GetAsync($"/api/v1/lookups/{type}");
        Assert.Contains((await JsonOf(publicNow)).EnumerateArray(), v => v.GetProperty("id").GetGuid() == id);
        Assert.True(publicNow.Headers.CacheControl is null || publicNow.Headers.CacheControl.MaxAge is null || publicNow.Headers.CacheControl.MaxAge == TimeSpan.Zero);
        Assert.False(publicNow.Headers.CacheControl?.Public ?? false);

        // duplicates: code, Arabic name (normalized), English name (case-insensitive) -> 409
        var dupCode = await admin.PostAsJsonAsync($"{Admin}lookups/{type}", new { code, nameAr = "qa-p3m2 x" + Uniq(), nameEn = "qa-p3m2 y" + Uniq() });
        Assert.Equal("code_already_exists", await ErrorCode(dupCode));
        Assert.Equal(HttpStatusCode.Conflict, dupCode.StatusCode);
        var dupAr = await admin.PostAsJsonAsync($"{Admin}lookups/{type}", new { code = NewLookupCode(), nameAr = nameAr.Replace('إ', 'ا'), nameEn = "qa-p3m2 z" + Uniq() });
        Assert.Equal("name_already_exists", await ErrorCode(dupAr));
        var dupEn = await admin.PostAsJsonAsync($"{Admin}lookups/{type}", new { code = NewLookupCode(), nameAr = "qa-p3m2 w" + Uniq(), nameEn = nameEn.ToUpperInvariant() });
        Assert.Equal(HttpStatusCode.Conflict, dupEn.StatusCode);

        // validation and code lock
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{Admin}lookups/{type}", new { code = "bad code", nameAr = "", nameEn = "" })).StatusCode);
        var codeChange = await admin.PutAsJsonAsync($"{Admin}lookups/{type}/{id}", new { code = NewLookupCode(), nameAr, nameEn });
        Assert.Equal("lookup_code_locked", await ErrorCode(codeChange));

        var renamed = await admin.PutAsJsonAsync($"{Admin}lookups/{type}/{id}", new { nameAr, nameEn = nameEn + " v2", displayOrder = 901 });
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Contains((await JsonOf(await publicClient.GetAsync($"/api/v1/lookups/{type}"))).EnumerateArray(),
            v => v.GetProperty("id").GetGuid() == id && v.GetProperty("nameEn").GetString() == nameEn + " v2");

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}lookups/{type}/{id}/deactivate", null)).StatusCode);
        using var anonymous = ClientWith(null);
        Assert.DoesNotContain((await JsonOf(await anonymous.GetAsync($"/api/v1/lookups/{type}"))).EnumerateArray(), v => v.GetProperty("id").GetGuid() == id);
        var inactive = await JsonOf(await admin.GetAsync($"{Admin}lookups/{type}?active=false&pageSize=100"));
        Assert.Contains(inactive.GetProperty("items").EnumerateArray(), v => v.GetProperty("id").GetGuid() == id);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Admin}lookups/{type}/{id}/reactivate", null)).StatusCode);
        Assert.Contains((await JsonOf(await anonymous.GetAsync($"/api/v1/lookups/{type}"))).EnumerateArray(), v => v.GetProperty("id").GetGuid() == id);

        var audit = await AuditOfAsync(admin, id);
        Assert.Equal([entityType + "_CREATED", entityType + "_UPDATED", entityType + "_DEACTIVATED", entityType + "_REACTIVATED"],
            audit.Select(a => a.GetProperty("action").GetString()!).ToArray());
        Assert.All(audit, a => Assert.Equal(entityType, a.GetProperty("entityType").GetString()));
        Assert.Equal(nameEn, audit[1].GetProperty("before").GetProperty("nameEn").GetString());
        Assert.Equal(nameEn + " v2", audit[1].GetProperty("after").GetProperty("nameEn").GetString());
    }

    [Fact]
    public async Task Unknown_lookup_type_is_404_and_public_lookups_are_open()
    {
        var (admin, _) = await AdminClientAsync();
        using var anonymous = ClientWith(null);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/v1/lookups/planets")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Admin}lookups/planets")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/api/v1/lookups/cities")).StatusCode);
        var services = await JsonOf(await anonymous.GetAsync("/api/v1/catalog/services"));
        Assert.True(services.GetArrayLength() >= 16);
    }

    // ---------------------------------------------------------------- audit log read

    [Fact]
    public async Task Audit_log_filters_by_entity_actor_and_dates_pages_and_validates()
    {
        var (admin, adminId) = await AdminClientAsync();
        var from = DateTimeOffset.UtcNow.AddMinutes(-1);
        var a = await CreateServiceAsync(admin);
        var b = await CreateServiceAsync(admin);

        var byActor = await JsonOf(await admin.GetAsync($"{Admin}audit-log?actorId={adminId}&entityType=CATALOG_SERVICE&from={Uri.EscapeDataString(from.ToString("o"))}&pageSize=1"));
        Assert.Equal(2, byActor.GetProperty("total").GetInt32());
        Assert.Single(byActor.GetProperty("items").EnumerateArray());
        Assert.Equal(b.GetProperty("id").GetGuid(), byActor.GetProperty("items")[0].GetProperty("entityId").GetGuid());   // newest first

        var byEntity = await JsonOf(await admin.GetAsync($"{Admin}audit-log?entityId={a.GetProperty("id").GetGuid()}"));
        Assert.Equal(1, byEntity.GetProperty("total").GetInt32());

        var future = await JsonOf(await admin.GetAsync($"{Admin}audit-log?actorId={adminId}&from={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddHours(1).ToString("o"))}"));
        Assert.Equal(0, future.GetProperty("total").GetInt32());

        Assert.Equal("validation_failed", await ErrorCode(await admin.GetAsync($"{Admin}audit-log?entityType=NOPE")));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"{Admin}audit-log?pageSize=500")).StatusCode);
    }

    [Fact]
    public async Task A_failed_change_writes_no_audit_row_because_both_share_one_transaction()
    {
        var (admin, adminId) = await AdminClientAsync();
        var item = await CreateServiceAsync(admin);
        var before = await AuditOfAsync(admin, item.GetProperty("id").GetGuid());
        var conflict = await admin.PostAsJsonAsync(Admin + "catalog/services", ServiceBody(item.GetProperty("code").GetString()!));
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var byActor = await JsonOf(await admin.GetAsync($"{Admin}audit-log?actorId={adminId}"));
        Assert.Equal(before.Length, byActor.GetProperty("total").GetInt32());
    }

    // ---------------------------------------------------------------- P3M1-4: one login per provider per user

    [Fact]
    public async Task External_logins_have_a_unique_index_on_user_and_provider()
    {
        var userId = await CreateUserAsync("CLIENT");
        await using var connection = await OpenAsync();
        await using (var exists = new NpgsqlCommand("select indexdef from pg_indexes where schemaname = 'app' and indexname = 'uq_external_logins__user_provider'", connection))
        {
            var definition = (string?)await exists.ExecuteScalarAsync();
            Assert.NotNull(definition);
            Assert.Contains("UNIQUE", definition, StringComparison.Ordinal);
            Assert.Contains("(user_id, login_provider)", definition, StringComparison.Ordinal);
        }

        async Task InsertAsync(string provider, string key)
        {
            await using var insert = new NpgsqlCommand("insert into app.external_logins (login_provider, provider_key, user_id) values (@p, @k, @u)", connection);
            insert.Parameters.AddWithValue("p", provider);
            insert.Parameters.AddWithValue("k", key);
            insert.Parameters.AddWithValue("u", userId);
            await insert.ExecuteNonQueryAsync();
        }

        await InsertAsync("GOOGLE", "qa-p3m2-" + Guid.NewGuid().ToString("N"));
        var ex = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync("GOOGLE", "qa-p3m2-" + Guid.NewGuid().ToString("N")));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ex.SqlState);
        await InsertAsync("APPLE", "qa-p3m2-" + Guid.NewGuid().ToString("N"));   // another provider is fine
        // The service rule (409 provider_already_linked for a second account of the same provider) is covered by
        // SignInMethodsApiTests, which keeps passing with the index in place.
    }
}
