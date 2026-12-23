using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Persistence;

namespace Platform.IntegrationTests;

/// <summary>DBA P5M2-3, P5M2-5, P5M2-7 against the local dsr_dev database; every test cleans up what it inserts.</summary>
[Trait("Category", "Integration")]
[Collection(ApiCollection.Name)]
public class IdempotencyPurgeTests(ApiFactory factory)
{
    private string Cs(string name) => factory.Services.GetRequiredService<IConfiguration>().GetConnectionString(name)
        ?? throw new InvalidOperationException("Connection string " + name + " is not configured");

    [Fact]
    public async Task Purger_removes_rows_older_than_24h_and_keeps_fresh_ones()
    {
        await using var migrator = new NpgsqlConnection(Cs("Migrator"));
        await migrator.OpenAsync(CancellationToken.None);
        await ExecAsync(migrator, "SET ROLE dsr_owner");
        var userId = (Guid)(await new NpgsqlCommand("SELECT id FROM app.users LIMIT 1", migrator).ExecuteScalarAsync())!;

        await using (var app = new NpgsqlConnection(Cs("Default")))
        {
            await app.OpenAsync(CancellationToken.None);
            await ExecAsync(app, "INSERT INTO app.idempotency_keys (user_id, idempotency_key, operation, request_hash, response_status, created_at) VALUES " +
                "('" + userId + "', 'purge-old', 'test', decode(repeat('00', 32), 'hex'), 200, now() - interval '25 hours')," +
                "('" + userId + "', 'purge-new', 'test', decode(repeat('00', 32), 'hex'), 200, now() - interval '1 hour')");
        }

        try
        {
            var deleted = await IdempotencyPurger.PurgeAsync(Cs("Retention"), IdempotencyPurger.Lifetime, CancellationToken.None);
            Assert.True(deleted >= 1);
            var left = (long)(await new NpgsqlCommand("SELECT count(*) FROM app.idempotency_keys WHERE user_id = '" + userId + "' AND idempotency_key IN ('purge-old','purge-new')", migrator).ExecuteScalarAsync())!;
            Assert.Equal(1, left);
            var kept = (string)(await new NpgsqlCommand("SELECT idempotency_key FROM app.idempotency_keys WHERE user_id = '" + userId + "' AND idempotency_key LIKE 'purge-%'", migrator).ExecuteScalarAsync())!;
            Assert.Equal("purge-new", kept);
        }
        finally
        {
            await ExecAsync(migrator, "SET ROLE dsr_owner; DELETE FROM app.idempotency_keys WHERE user_id = '" + userId + "' AND idempotency_key LIKE 'purge-%'");
        }
    }

    [Fact]
    public async Task App_role_cannot_update_idempotency_keys_or_delete_assignments()
    {
        await using var app = new NpgsqlConnection(Cs("Default"));
        await app.OpenAsync(CancellationToken.None);
        foreach (var sql in new[] { "UPDATE app.idempotency_keys SET operation = 'x'", "DELETE FROM app.service_assignments" })
        {
            await using var tx = await app.BeginTransactionAsync(CancellationToken.None);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var cmd = new NpgsqlCommand(sql, app, tx);
                await cmd.ExecuteNonQueryAsync(CancellationToken.None);
            });
            Assert.Equal("42501", ex.SqlState);
        }
    }

    [Fact]
    public async Task Declined_assignment_needs_a_reason_of_at_least_10_characters()
    {
        await using var migrator = new NpgsqlConnection(Cs("Migrator"));
        await migrator.OpenAsync(CancellationToken.None);
        var def = (string?)await new NpgsqlCommand(
            "SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = 'ck_service_assignments__decline_min' AND convalidated", migrator).ExecuteScalarAsync();
        Assert.NotNull(def);
        Assert.Contains("10", def);
    }

    private static async Task ExecAsync(NpgsqlConnection c, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync(CancellationToken.None);
    }
}
