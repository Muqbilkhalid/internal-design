using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Platform.Modules.Notifications.Application;

namespace Platform.Modules.Notifications;

/// <summary>
/// Runs the outbox dispatcher and the jobs (reminders, chat digest) in ONE host. <c>Notifications:DispatcherHost</c> = <c>Api</c> (default)
/// or <c>Worker</c> picks it; the other host registers nothing, so they never run twice. <c>Notifications:WorkerEnabled=false</c> turns
/// it off (tests). Every step is idempotent and a failed round is logged and retried.
/// </summary>
public sealed class NotificationHostedService(IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider clock, ILogger<NotificationHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Notifications:WorkerEnabled", true))
        {
            return;
        }

        var options = new ReminderOptions(configuration);
        var poll = TimeSpan.FromSeconds(Math.Max(configuration.GetValue("Notifications:PollSeconds", 3), 1));
        DateTimeOffset nextReminders = default, nextDigest = default;
        using var timer = new PeriodicTimer(poll);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var now = clock.GetUtcNow();
                    if (now >= nextReminders)
                    {
                        var jobs = scope.ServiceProvider.GetRequiredService<ReminderJobs>();
                        await jobs.RemindPendingOffersAsync(stoppingToken);
                        await jobs.RemindInactiveClientsAsync(stoppingToken);
                        nextReminders = now + options.ReminderInterval;
                    }

                    if (now >= nextDigest)
                    {
                        await scope.ServiceProvider.GetRequiredService<ReminderJobs>().SendChatDigestsAsync(stoppingToken);
                        nextDigest = now + options.DigestInterval;
                    }

                    var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
                    await dispatcher.ProcessOutboxAsync(stoppingToken);
                    await dispatcher.SendDueAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Notification round failed");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }
}

public static class NotificationHostExtensions
{
    public const string HostKey = "Notifications:DispatcherHost";

    /// <summary>Which host runs the dispatcher and the jobs (default <c>Api</c>).</summary>
    public static string SelectedHost(IConfiguration configuration) => configuration[HostKey] is { Length: > 0 } v ? v : "Api";

    /// <summary>Registers the hosted service only when <paramref name="hostName"/> is the selected host.</summary>
    public static IServiceCollection AddNotificationHost(this IServiceCollection services, IConfiguration configuration, string hostName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        if (string.Equals(SelectedHost(configuration), hostName, StringComparison.OrdinalIgnoreCase))
        {
            services.AddHostedService<NotificationHostedService>();
        }

        return services;
    }
}
