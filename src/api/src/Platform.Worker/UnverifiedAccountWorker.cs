using Platform.Modules.Identity.Application;

namespace Platform.Worker;

/// <summary>p8 M7: every 6 hours closes email sign-ups not verified within <c>Auth:UnverifiedAccountDays</c> (7). See <see cref="UnverifiedAccountCleaner"/>.</summary>
public sealed class UnverifiedAccountWorker(IServiceScopeFactory scopes, ILogger<UnverifiedAccountWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<UnverifiedAccountCleaner>().RunAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unverified sign-up cleanup failed; it will retry in {Interval}", Interval);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
