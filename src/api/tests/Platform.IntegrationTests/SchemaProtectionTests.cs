using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Platform.IntegrationTests;

/// <summary>
/// Proves the database protections of ERD v1.1 section 3.1 on the local dsr_dev database. Every test works inside a
/// transaction that is rolled back (never committed), so no data is left behind.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public class SchemaProtectionTests(ApiFactory factory)
{
    private const string InsufficientPrivilege = "42501";
    private const string CheckViolation = "23514";

    public static TheoryData<string> HistoryTables => new() { "service_status_history", "assignment_history", "audit_log", "security_events" };

    private async Task<NpgsqlConnection> OpenAsync(string name)
    {
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var connection = new NpgsqlConnection(configuration.GetConnectionString(name)
            ?? throw new InvalidOperationException("Connection string " + name + " is not configured"));
        await connection.OpenAsync(CancellationToken.None);
        return connection;
    }

    private static async Task<string> ExecuteExpectingErrorAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(CancellationToken.None));
        return ex.SqlState;
    }

    [Theory]
    [MemberData(nameof(HistoryTables))]
    public async Task App_role_cannot_update_or_delete_history_tables(string table)
    {
        await using var connection = await OpenAsync("Default");

        await using (var tx = await connection.BeginTransactionAsync(CancellationToken.None))
        {
            Assert.Equal(InsufficientPrivilege, await ExecuteExpectingErrorAsync(connection, tx, $"update app.{table} set id = id"));
        }

        await using (var tx = await connection.BeginTransactionAsync(CancellationToken.None))
        {
            Assert.Equal(InsufficientPrivilege, await ExecuteExpectingErrorAsync(connection, tx, $"delete from app.{table}"));
        }

        await using (var tx = await connection.BeginTransactionAsync(CancellationToken.None))
        {
            Assert.Equal(InsufficientPrivilege, await ExecuteExpectingErrorAsync(connection, tx, $"truncate app.{table}"));
        }
    }

    [Fact]
    public async Task Append_only_trigger_rejects_update_and_delete_even_for_the_owner()
    {
        // dsr_migrator runs as dsr_owner: it has every privilege, so only the trigger can stop it.
        await using var connection = await OpenAsync("Migrator");
        await using var tx = await connection.BeginTransactionAsync(CancellationToken.None);
        var userId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var serviceId = Guid.NewGuid();
        var historyId = Guid.NewGuid();
        await using (var insert = new NpgsqlCommand(
            "insert into app.users (id, user_name, normalized_user_name, full_name) values (@u, @u::text, @u::text, 'Test client'); " +
            "insert into app.projects (id, reference, client_id, title) values (@p, 'PRJ-TEST-000001', @u, 'Test'); " +
            "insert into app.project_services (id, project_id, service_no, reference, catalog_service_id, service_type) " +
            "  select @s, @p, 1, 'PRJ-TEST-000001-S01', id, service_type from app.catalog_services where code = 'D-01'; " +
            "insert into app.service_status_history (id, project_service_id, project_id, transition_code, from_status, to_status, actor_type, trigger_event, revisions_used) " +
            "  values (@h, @s, @p, 'T-01', null, 'SUBMITTED', 'SYSTEM', 'TEST', 0)", connection, tx))
        {
            insert.Parameters.AddWithValue("u", userId);
            insert.Parameters.AddWithValue("p", projectId);
            insert.Parameters.AddWithValue("s", serviceId);
            insert.Parameters.AddWithValue("h", historyId);
            await insert.ExecuteNonQueryAsync(CancellationToken.None);
        }

        await tx.SaveAsync("after_insert", CancellationToken.None);
        Assert.Equal(InsufficientPrivilege, await ExecuteExpectingErrorAsync(connection, tx, "update app.service_status_history set reason = 'tamper'"));
        await tx.RollbackAsync("after_insert", CancellationToken.None);
        Assert.Equal(InsufficientPrivilege, await ExecuteExpectingErrorAsync(connection, tx, "delete from app.service_status_history"));
        await tx.RollbackAsync(CancellationToken.None);
    }

    // ---- B1-1 / P3M1-1: app.consents is append-only except clearing ip; B1-2: the overview view is read-only.

    private const string ConsentSetup =
        "insert into app.users (id, user_name, normalized_user_name, full_name) values ('00000000-0000-0000-0000-00000000c001', 'c1', 'C1', 'T'); " +
        "insert into app.consents (id, user_id, document_type, document_version, language, channel, ip) " +
        "values ('00000000-0000-0000-0000-00000000c002', '00000000-0000-0000-0000-00000000c001', 'TERMS', '2026-12', 'EN', 'WEB', '203.0.113.7')";

    private async Task<(NpgsqlConnection Connection, NpgsqlTransaction Tx)> ConsentRowAsync()
    {
        // dsr_app itself inserts the row (it keeps INSERT); everything is rolled back by the caller.
        var connection = await OpenAsync("Default");
        var tx = await connection.BeginTransactionAsync(CancellationToken.None);
        await using (var setup = new NpgsqlCommand(ConsentSetup, connection, tx))
        {
            await setup.ExecuteNonQueryAsync(CancellationToken.None);
        }

        return (connection, tx);
    }

    [Fact]
    public async Task Consents_ip_can_be_cleared_by_the_app_role()
    {
        var (connection, tx) = await ConsentRowAsync();
        await using (connection)
        await using (tx)
        {
            await using var update = new NpgsqlCommand("update app.consents set ip = null where user_id = '00000000-0000-0000-0000-00000000c001'", connection, tx);
            Assert.Equal(1, await update.ExecuteNonQueryAsync(CancellationToken.None));
            await tx.RollbackAsync(CancellationToken.None);
        }
    }

    [Theory]
    [InlineData("update app.consents set document_version = 'x'", "42501")]            // no column privilege
    [InlineData("update app.consents set ip = '203.0.113.8'", "42501")]                 // ip allowed, but only to NULL: trigger
    [InlineData("update app.consents set ip = null, language = 'AR'", "42501")]         // other column: privilege error
    [InlineData("delete from app.consents", "42501")]
    [InlineData("truncate app.consents", "42501")]
    public async Task Consents_reject_any_change_except_clearing_ip(string sql, string expectedState)
    {
        var (connection, tx) = await ConsentRowAsync();
        await using (connection)
        await using (tx)
        {
            Assert.Equal(expectedState, await ExecuteExpectingErrorAsync(connection, tx, sql));
            await tx.RollbackAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Consents_trigger_stops_even_the_owner_from_changing_other_columns_or_deleting()
    {
        await using var connection = await OpenAsync("Migrator");
        await using var tx = await connection.BeginTransactionAsync(CancellationToken.None);
        await using (var setup = new NpgsqlCommand(ConsentSetup, connection, tx))
        {
            await setup.ExecuteNonQueryAsync(CancellationToken.None);
        }

        await tx.SaveAsync("s", CancellationToken.None);
        Assert.Equal(InsufficientPrivilege, await ExecuteExpectingErrorAsync(connection, tx, "update app.consents set language = 'AR'"));
        await tx.RollbackAsync("s", CancellationToken.None);
        Assert.Equal(InsufficientPrivilege, await ExecuteExpectingErrorAsync(connection, tx, "delete from app.consents"));
        await tx.RollbackAsync(CancellationToken.None);
    }

    [Fact]
    public async Task No_retention_policy_covers_consents_and_their_delete_trigger_never_allows_a_purge()
    {
        // B1-11 (client decision 2026-12-21): consent records have no deletion date.
        await using var connection = await OpenAsync("Migrator");
        await using (var policies = new NpgsqlCommand("select count(*) from app.retention_policies where policy_key ilike '%CONSENT%' or applies_to ilike '%consent%'", connection))
        {
            Assert.Equal(0L, await policies.ExecuteScalarAsync(CancellationToken.None));
        }

        // Even if a CONSENTS policy were added later, the DELETE trigger does not consult the retention policy at all.
        await using var def = new NpgsqlCommand("select pg_get_functiondef(p.oid) from pg_trigger t join pg_proc p on p.oid = t.tgfoid where t.tgname = 'trg_consents_append_only'", connection);
        var source = (string?)await def.ExecuteScalarAsync(CancellationToken.None);
        Assert.NotNull(source);
        Assert.DoesNotContain("retention_delete_allowed", source, StringComparison.Ordinal);
        Assert.Contains("never allowed", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task App_role_cannot_write_the_freelancer_overview_view()
    {
        await using var connection = await OpenAsync("Default");
        await using var command = new NpgsqlCommand(
            "select has_table_privilege('dsr_app', 'app.v_freelancer_overview', 'SELECT'), " +
            "has_table_privilege('dsr_app', 'app.v_freelancer_overview', 'INSERT'), " +
            "has_table_privilege('dsr_app', 'app.v_freelancer_overview', 'UPDATE'), " +
            "has_table_privilege('dsr_app', 'app.v_freelancer_overview', 'DELETE')", connection);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken.None);
        Assert.True(await reader.ReadAsync(CancellationToken.None));
        Assert.True(reader.GetBoolean(0));
        Assert.False(reader.GetBoolean(1));
        Assert.False(reader.GetBoolean(2));
        Assert.False(reader.GetBoolean(3));
    }

    [Fact]
    public async Task A_client_cannot_also_hold_the_admin_role()
    {
        await using var connection = await OpenAsync("Migrator");
        await using var tx = await connection.BeginTransactionAsync(CancellationToken.None);
        await using (var setup = new NpgsqlCommand(
            "insert into app.users (id, user_name, normalized_user_name, full_name) values ('00000000-0000-0000-0000-00000000b001', 'u1', 'U1', 'T'); " +
            "insert into app.role_grants (id, user_id, role) values ('00000000-0000-0000-0000-00000000b002', '00000000-0000-0000-0000-00000000b001', 'CLIENT'); " +
            "insert into app.role_grants (id, user_id, role) values ('00000000-0000-0000-0000-00000000b003', '00000000-0000-0000-0000-00000000b001', 'ADMIN')", connection, tx))
        {
            await setup.ExecuteNonQueryAsync(CancellationToken.None);
        }

        Assert.Equal(CheckViolation, await ExecuteExpectingErrorAsync(connection, tx, "set constraints all immediate"));
        await tx.RollbackAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Catalog_has_16_services_and_arabic_search_normalizes()
    {
        await using var connection = await OpenAsync("Default");
        await using var command = new NpgsqlCommand(
            // Only the 16 seeded codes (D-01..D-08, I-01..I-08): services added by admins or e2e tests on a shared DB don't count.
            "select (select count(*) from app.catalog_services where is_active and code ~ '^[DI]-0[1-8]$'), " +
            "app.normalize_search(U&'\\0645\\062F\\0631\\0633\\0629') = app.normalize_search(U&'\\0645\\062F\\0631\\0633\\0647')", connection);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken.None);

        Assert.True(await reader.ReadAsync(CancellationToken.None));
        Assert.Equal(16L, reader.GetInt64(0));
        Assert.True(reader.GetBoolean(1));
    }
}
