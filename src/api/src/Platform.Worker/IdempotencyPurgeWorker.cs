using Platform.Persistence;

namespace Platform.Worker;

/// <summary>Hourly purge of expired idempotency keys, run with the <c>Retention</c> connection (<c>dsr_retention</c>). DBA P5M2-3.</summary>
public sealed class IdempotencyPurgeWorker(IConfiguration configuration, ILogger<IdempotencyPurgeWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connectionString = configuration.GetConnectionString(PersistenceServiceCollectionExtensions.RetentionConnectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            logger.LogError("Connection string '{Name}' is not configured: expired idempotency keys will NOT be purged.", PersistenceServiceCollectionExtensions.RetentionConnectionName);
            return;
        }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                var deleted = await IdempotencyPurger.PurgeAsync(connectionString, IdempotencyPurger.Lifetime, stoppingToken);
                logger.LogInformation("Idempotency purge removed {Count} expired rows", deleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Idempotency purge failed; it will retry in {Interval}", Interval);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
