using Platform.Modules.Notifications.Application;
using Platform.Persistence;

namespace Platform.Worker;

/// <summary>
/// Hourly purge of expired notifications, outbox messages and device rows per <c>retention_policies</c>, run with the <c>Retention</c>
/// connection (<c>dsr_retention</c>). Always on in the Worker (it does not depend on <c>Notifications:DispatcherHost</c>).
/// </summary>
public sealed class NotificationRetentionWorker(IConfiguration configuration, ModelAssemblies assemblies, TimeProvider clock, ILogger<NotificationRetentionWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connectionString = configuration.GetConnectionString(PersistenceServiceCollectionExtensions.RetentionConnectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            logger.LogError("Connection string '{Name}' is not configured: expired notifications, outbox rows and devices will NOT be purged.", PersistenceServiceCollectionExtensions.RetentionConnectionName);
            return;
        }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var db = NotificationRetentionPurger.CreateRetentionContext(connectionString, assemblies);
                var result = await new NotificationRetentionPurger(db, clock).PurgeAsync(stoppingToken);
                logger.LogInformation("Notification retention purge removed {Total} rows (notifications {N}, outbox processed {P}, outbox dead {D}, devices disabled {Dd}, devices unseen {Du})",
                    result.Total, result.Notifications, result.OutboxProcessed, result.OutboxDead, result.DevicesDisabled, result.DevicesUnseen);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Notification retention purge failed; it will retry in {Interval}", Interval);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
