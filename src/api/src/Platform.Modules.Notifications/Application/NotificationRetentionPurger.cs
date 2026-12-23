using Microsoft.EntityFrameworkCore;
using Platform.Modules.Notifications.Domain;
using Platform.Modules.Workflow.Application;
using Platform.Persistence;

namespace Platform.Modules.Notifications.Application;

/// <summary>Rows removed by one purge run (B5 carry-over: notifications, outbox and devices per <c>retention_policies</c>).</summary>
public sealed record NotificationPurgeResult(int Notifications, int OutboxProcessed, int OutboxDead, int DevicesDisabled, int DevicesUnseen)
{
    public int Total => Notifications + OutboxProcessed + OutboxDead + DevicesDisabled + DevicesUnseen;
}

/// <summary>
/// Deletes expired notifications, outbox messages (their dispatches go with them: ON DELETE CASCADE) and device rows. The periods are read
/// from <c>app.retention_policies</c> on every run (NOTIFICATIONS, OUTBOX_PROCESSED, OUTBOX_DEAD, USER_DEVICES_DISABLED, USER_DEVICES_UNSEEN),
/// so a changed policy applies at once. Meant to run on a context built with the <c>Retention</c> connection (<c>dsr_retention</c>); deletes in
/// batches so a backlog never holds a long lock. "Now" comes from the <see cref="TimeProvider"/> so tests can move the clock.
/// </summary>
public sealed class NotificationRetentionPurger(AppDbContext db, TimeProvider clock)
{
    public const int BatchSize = 5000;

    /// <summary>A context on the retention login (the model comes from the registered module assemblies).</summary>
    public static AppDbContext CreateRetentionContext(string retentionConnectionString, ModelAssemblies assemblies)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(retentionConnectionString);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(retentionConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        return new AppDbContext(options, assemblies);
    }

    public async Task<NotificationPurgeResult> PurgeAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();

        var notifications = await CutoffAsync("NOTIFICATIONS", now, ct);
        var processed = await CutoffAsync("OUTBOX_PROCESSED", now, ct);
        var dead = await CutoffAsync("OUTBOX_DEAD", now, ct);
        var disabled = await CutoffAsync("USER_DEVICES_DISABLED", now, ct);
        var unseen = await CutoffAsync("USER_DEVICES_UNSEEN", now, ct);

        var nCount = await BatchesAsync(
            () => db.Set<Notification>().Where(x => x.CreatedAt < notifications).OrderBy(x => x.CreatedAt).Take(BatchSize).ExecuteDeleteAsync(ct));
        var pCount = await BatchesAsync(
            () => db.Set<OutboxMessage>().Where(x => x.Status == "PROCESSED" && x.ProcessedAt != null && x.ProcessedAt < processed)
                .OrderBy(x => x.ProcessedAt).Take(BatchSize).ExecuteDeleteAsync(ct));
        var dCount = await BatchesAsync(
            () => db.Set<OutboxMessage>().Where(x => x.Status == "DEAD" && x.OccurredAt < dead)
                .OrderBy(x => x.OccurredAt).Take(BatchSize).ExecuteDeleteAsync(ct));
        var devDisabled = await BatchesAsync(
            () => db.Set<UserDevice>().Where(x => x.DisabledAt != null && x.DisabledAt < disabled)
                .OrderBy(x => x.DisabledAt).Take(BatchSize).ExecuteDeleteAsync(ct));
        var devUnseen = await BatchesAsync(
            () => db.Set<UserDevice>().Where(x => x.LastSeenAt < unseen).OrderBy(x => x.LastSeenAt).Take(BatchSize).ExecuteDeleteAsync(ct));

        return new NotificationPurgeResult(nCount, pCount, dCount, devDisabled, devUnseen);
    }

    private async Task<DateTimeOffset> CutoffAsync(string policyKey, DateTimeOffset now, CancellationToken ct)
    {
        // The database subtracts the interval (calendar months and years), so no interval is read into a TimeSpan.
        var cutoffs = await db.Database
            .SqlQuery<DateTimeOffset>($"SELECT ({now}::timestamptz - retain_for) AS \"Value\" FROM app.retention_policies WHERE policy_key = {policyKey}")
            .ToListAsync(ct);
        return cutoffs.Count == 0 ? DateTimeOffset.MinValue : cutoffs[0];   // a missing policy deletes nothing
    }

    private static async Task<int> BatchesAsync(Func<Task<int>> deleteBatch)
    {
        var total = 0;
        while (true)
        {
            var deleted = await deleteBatch();
            total += deleted;
            if (deleted < BatchSize) { return total; }
        }
    }
}
