using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Platform.IntegrationTests;

/// <summary>
/// Migration B4AdminAggregates (p7 M3 t2): the trigger-maintained tables <c>service_status_counts</c>, <c>client_wait_services</c> and
/// <c>freelancer_workload</c> always equal the aggregate they replace, and the grants / guard of P7M3-5 and -6 hold.
/// Every test runs in a transaction that is rolled back.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public class AdminAggregatesTests(ApiFactory factory)
{
    private const string Reconcile = """
        select
          (select count(*) from (
             select status, count(*)::int n from app.project_services group by status
             except select status, services_count from app.service_status_counts where services_count > 0) a)
        + (select count(*) from (
             select status, services_count from app.service_status_counts where services_count > 0
             except select status, count(*)::int from app.project_services group by status) b)
        + (select count(*) from (
             select s.id, p.client_id, s.status_changed_at from app.project_services s join app.projects p on p.id = s.project_id
              where s.status in ('AWAITING_CLIENT','DELIVERED','PENDING_CLIENT_APPROVAL')
             except select project_service_id, client_id, waiting_since from app.client_wait_services) c)
        + (select count(*) from (
             select project_service_id, client_id, waiting_since from app.client_wait_services
             except select s.id, p.client_id, s.status_changed_at from app.project_services s join app.projects p on p.id = s.project_id
              where s.status in ('AWAITING_CLIENT','DELIVERED','PENDING_CLIENT_APPROVAL')) d)
        + (select count(*) from (
             select freelancer_id, count(*) filter (where state in ('AWAITING_CLIENT_APPROVAL','ACTIVE'))::int o, count(*) filter (where state = 'OFFERED')::int p
               from app.service_assignments where state in ('OFFERED','AWAITING_CLIENT_APPROVAL','ACTIVE') group by freelancer_id
             except select freelancer_id, open_workload, pending_offers from app.freelancer_workload where open_workload > 0 or pending_offers > 0) e)
        + (select count(*) from (
             select freelancer_id, open_workload, pending_offers from app.freelancer_workload where open_workload > 0 or pending_offers > 0
             except select freelancer_id, count(*) filter (where state in ('AWAITING_CLIENT_APPROVAL','ACTIVE'))::int, count(*) filter (where state = 'OFFERED')::int
               from app.service_assignments where state in ('OFFERED','AWAITING_CLIENT_APPROVAL','ACTIVE') group by freelancer_id) f)
        """;

    private async Task<NpgsqlConnection> OpenAsync(string name)
    {
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var connection = new NpgsqlConnection(configuration.GetConnectionString(name)
            ?? throw new InvalidOperationException("Connection string " + name + " is not configured"));
        await connection.OpenAsync(CancellationToken.None);
        return connection;
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection c, NpgsqlTransaction tx, string sql, params (string, object)[] args)
    {
        await using var cmd = new NpgsqlCommand(sql, c, tx);
        foreach (var (name, value) in args) { cmd.Parameters.AddWithValue(name, value); }
        return (T)(await cmd.ExecuteScalarAsync(CancellationToken.None))!;
    }

    private static async Task ExecAsync(NpgsqlConnection c, NpgsqlTransaction tx, string sql, params (string, object)[] args)
    {
        await using var cmd = new NpgsqlCommand(sql, c, tx);
        foreach (var (name, value) in args) { cmd.Parameters.AddWithValue(name, value); }
        await cmd.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private static Task<long> MismatchesAsync(NpgsqlConnection c, NpgsqlTransaction tx) => ScalarAsync<long>(c, tx, Reconcile);

    [Fact]
    public async Task Counters_stay_equal_to_the_aggregates_across_create_move_cancel_assign_reassign_and_delete()
    {
        await using var c = await OpenAsync("Migrator");
        await using var tx = await c.BeginTransactionAsync(CancellationToken.None);
        Assert.Equal(0, await MismatchesAsync(c, tx));   // the dev database starts consistent (backfill + triggers)

        var client = Guid.NewGuid(); var f1 = Guid.NewGuid(); var f2 = Guid.NewGuid();
        var project = Guid.NewGuid(); var svc = Guid.NewGuid(); var svc2 = Guid.NewGuid();
        foreach (var u in new[] { client, f1, f2 })
        {
            await ExecAsync(c, tx, "insert into app.users (id, user_name, normalized_user_name, full_name) values (@u, @u::text, @u::text, 'Aggregate test')", ("u", u));
        }

        await ExecAsync(c, tx, "insert into app.projects (id, reference, client_id, title) values (@p, 'PRJ-AGG-000001', @c, 'Agg')", ("p", project), ("c", client));
        var before = await ScalarAsync<long>(c, tx, "select coalesce(sum(services_count),0) from app.service_status_counts");

        // create
        await ExecAsync(c, tx,
            "insert into app.project_services (id, project_id, service_no, reference, catalog_service_id, service_type, status) " +
            "select @s, @p, 1, 'PRJ-AGG-000001-S01', id, service_type, 'SUBMITTED' from app.catalog_services where code = 'D-01'", ("s", svc), ("p", project));
        await ExecAsync(c, tx,
            "insert into app.project_services (id, project_id, service_no, reference, catalog_service_id, service_type, status) " +
            "select @s, @p, 2, 'PRJ-AGG-000001-S02', id, service_type, 'SUBMITTED' from app.catalog_services where code = 'D-02'", ("s", svc2), ("p", project));
        Assert.Equal(before + 2, await ScalarAsync<long>(c, tx, "select coalesce(sum(services_count),0) from app.service_status_counts"));
        Assert.Equal(0, await MismatchesAsync(c, tx));

        // assign (offer), accept
        var assignment = Guid.NewGuid();
        await ExecAsync(c, tx,
            "insert into app.service_assignments (id, project_service_id, project_id, freelancer_id, assignment_type, state) values (@a, @s, @p, @f, 'ADMIN_ASSIGNMENT', 'OFFERED')",
            ("a", assignment), ("s", svc), ("p", project), ("f", f1));
        await ExecAsync(c, tx, "update app.project_services set status = 'PENDING_ACCEPTANCE', current_assignment_id = @a, current_freelancer_id = @f, status_changed_at = now() where id = @s",
            ("s", svc), ("a", assignment), ("f", f1));
        Assert.Equal((0, 1), await WorkloadAsync(c, tx, f1));
        Assert.Equal(0, await MismatchesAsync(c, tx));
        await ExecAsync(c, tx, "update app.service_assignments set state = 'ACTIVE' where id = @a", ("a", assignment));
        await ExecAsync(c, tx, "update app.project_services set status = 'IN_PROGRESS' where id = @s", ("s", svc));
        Assert.Equal((1, 0), await WorkloadAsync(c, tx, f1));
        Assert.Equal(0, await MismatchesAsync(c, tx));

        // delivery: the service waits for the client
        await ExecAsync(c, tx, "update app.project_services set status = 'DELIVERED', status_changed_at = now() - interval '5 days' where id = @s", ("s", svc));
        Assert.Equal(1L, await ScalarAsync<long>(c, tx, "select count(*) from app.client_wait_services where project_service_id = @s and client_id = @c", ("s", svc), ("c", client)));
        Assert.Equal(0, await MismatchesAsync(c, tx));
        await ExecAsync(c, tx, "update app.project_services set status = 'REVISION', status_changed_at = now() where id = @s", ("s", svc));
        Assert.Equal(0L, await ScalarAsync<long>(c, tx, "select count(*) from app.client_wait_services where project_service_id = @s", ("s", svc)));
        Assert.Equal(0, await MismatchesAsync(c, tx));

        // reassign: the old assignment ends, a new offer goes to f2; then the offer is moved to f1 (freelancer_id change)
        await ExecAsync(c, tx, "update app.service_assignments set state = 'WITHDRAWN', ended_at = now(), end_reason = 'REASSIGNED' where id = @a", ("a", assignment));
        Assert.Equal((0, 0), await WorkloadAsync(c, tx, f1));
        var second = Guid.NewGuid();
        await ExecAsync(c, tx,
            "insert into app.service_assignments (id, project_service_id, project_id, freelancer_id, assignment_type, state) values (@a, @s, @p, @f, 'REASSIGNMENT', 'OFFERED')",
            ("a", second), ("s", svc), ("p", project), ("f", f2));
        Assert.Equal((0, 1), await WorkloadAsync(c, tx, f2));
        await ExecAsync(c, tx, "update app.service_assignments set freelancer_id = @f where id = @a", ("a", second), ("f", f1));
        Assert.Equal((0, 0), await WorkloadAsync(c, tx, f2));
        Assert.Equal((0, 1), await WorkloadAsync(c, tx, f1));
        Assert.Equal(0, await MismatchesAsync(c, tx));

        // cancel and complete
        await ExecAsync(c, tx, "update app.service_assignments set state = 'WITHDRAWN', ended_at = now(), end_reason = 'SERVICE_CANCELLED' where id = @a", ("a", second));
        await ExecAsync(c, tx, "update app.project_services set status = 'CANCELLED', cancelled_at = now() where id = @s", ("s", svc));
        var third = Guid.NewGuid();
        await ExecAsync(c, tx,
            "insert into app.service_assignments (id, project_service_id, project_id, freelancer_id, assignment_type, state, ended_at) values (@a, @s, @p, @f, 'ADMIN_ASSIGNMENT', 'COMPLETED', now())",
            ("a", third), ("s", svc2), ("p", project), ("f", f2));
        await ExecAsync(c, tx, "update app.project_services set status = 'COMPLETED', current_assignment_id = @a, current_freelancer_id = @f, completed_at = now() where id = @s", ("s", svc2), ("a", third), ("f", f2));
        Assert.Equal((0, 0), await WorkloadAsync(c, tx, f1));
        Assert.Equal(0, await MismatchesAsync(c, tx));

        // delete (what the retention purge does)
        await ExecAsync(c, tx, "update app.project_services set status = 'AWAITING_CLIENT', awaiting_return_status = 'IN_PROGRESS', completed_at = null where id = @s", ("s", svc2));
        Assert.Equal(1L, await ScalarAsync<long>(c, tx, "select count(*) from app.client_wait_services where project_service_id = @s", ("s", svc2)));
        await ExecAsync(c, tx, "update app.project_services set current_assignment_id = null, current_freelancer_id = null, status = 'CANCELLED', awaiting_return_status = null, cancelled_at = now(), completed_at = null where project_id = @p", ("p", project));
        await ExecAsync(c, tx, "delete from app.service_assignments where project_service_id in (@a, @b)", ("a", svc), ("b", svc2));
        await ExecAsync(c, tx, "delete from app.project_services where project_id = @p", ("p", project));
        Assert.Equal(before, await ScalarAsync<long>(c, tx, "select coalesce(sum(services_count),0) from app.service_status_counts"));
        Assert.Equal(0, await MismatchesAsync(c, tx));
        await tx.RollbackAsync(CancellationToken.None);
    }

    private static async Task<(int Open, int Pending)> WorkloadAsync(NpgsqlConnection c, NpgsqlTransaction tx, Guid freelancer)
    {
        await using var cmd = new NpgsqlCommand("select open_workload, pending_offers from app.freelancer_workload where freelancer_id = @f", c, tx);
        cmd.Parameters.AddWithValue("f", freelancer);
        await using var r = await cmd.ExecuteReaderAsync(CancellationToken.None);
        return await r.ReadAsync(CancellationToken.None) ? (r.GetInt32(0), r.GetInt32(1)) : (0, 0);
    }

    [Fact]
    public async Task Overview_view_reads_the_maintained_workload()
    {
        await using var c = await OpenAsync("Migrator");
        await using var tx = await c.BeginTransactionAsync(CancellationToken.None);
        // the view and the table agree for every freelancer profile
        var diff = await ScalarAsync<long>(c, tx,
            "select count(*) from app.v_freelancer_overview v left join app.freelancer_workload w on w.freelancer_id = v.freelancer_id " +
            "where v.open_workload <> coalesce(w.open_workload, 0) or v.pending_offers <> coalesce(w.pending_offers, 0)");
        Assert.Equal(0L, diff);
        await tx.RollbackAsync(CancellationToken.None);
    }

    [Theory]
    [InlineData("service_status_counts")]
    [InlineData("client_wait_services")]
    [InlineData("freelancer_workload")]
    [InlineData("freelancer_rating_summary")]
    public async Task App_and_retention_roles_can_only_read_the_maintained_tables(string table)
    {
        await using var c = await OpenAsync("Migrator");
        foreach (var role in new[] { "dsr_app", "dsr_retention" })
        {
            Assert.True(await ScalarAsync<bool>(c, null!, $"select has_table_privilege('{role}', 'app.{table}', 'SELECT')"));
            foreach (var privilege in new[] { "INSERT", "UPDATE", "DELETE", "TRUNCATE" })
            {
                Assert.False(await ScalarAsync<bool>(c, null!, $"select has_table_privilege('{role}', 'app.{table}', '{privilege}')"), $"{role} must not have {privilege} on {table}");
            }
        }
    }

    [Fact]
    public async Task App_role_cannot_change_or_delete_chat_records_and_the_attachment_guard_exists()
    {
        await using var c = await OpenAsync("Migrator");
        Assert.False(await ScalarAsync<bool>(c, null!, "select has_table_privilege('dsr_app', 'app.chat_message_attachments', 'UPDATE')"));
        Assert.False(await ScalarAsync<bool>(c, null!, "select has_table_privilege('dsr_app', 'app.chat_message_attachments', 'DELETE')"));
        Assert.False(await ScalarAsync<bool>(c, null!, "select has_table_privilege('dsr_app', 'app.chat_messages', 'DELETE')"));
        Assert.True(await ScalarAsync<bool>(c, null!, "select has_table_privilege('dsr_retention', 'app.chat_message_attachments', 'DELETE')"));
        Assert.Equal(1L, await ScalarAsync<long>(c, null!, "select count(*) from pg_trigger where tgname = 'trg_chat_message_attachments_guard' and not tgisinternal"));
    }
}
