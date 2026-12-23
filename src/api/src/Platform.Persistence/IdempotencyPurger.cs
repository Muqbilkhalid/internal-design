using Npgsql;

namespace Platform.Persistence;

/// <summary>
/// Deletes expired <c>idempotency_keys</c> rows (architecture 11.5.1: the stored answer lives 24 h; DBA finding P5M2-3).
/// Meant to run under the <c>dsr_retention</c> login (SELECT, DELETE on the table). Deletes in batches so a large backlog
/// never holds a long lock; uses <c>ix_idempotency_keys__created</c>.
/// </summary>
public static class IdempotencyPurger
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
    public const int BatchSize = 5000;

    /// <summary>Returns the number of rows deleted.</summary>
    public static async Task<int> PurgeAsync(string connectionString, TimeSpan olderThan, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        var total = 0;
        while (true)
        {
            await using var command = new NpgsqlCommand(
                "DELETE FROM app.idempotency_keys WHERE ctid IN (SELECT ctid FROM app.idempotency_keys WHERE created_at < now() - @age LIMIT @batch)",
                connection);
            command.Parameters.AddWithValue("age", olderThan);
            command.Parameters.AddWithValue("batch", BatchSize);
            var deleted = await command.ExecuteNonQueryAsync(ct);
            total += deleted;
            if (deleted < BatchSize) return total;
        }
    }
}
