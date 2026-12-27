using System.Net;
using Microsoft.Extensions.Logging;
using Platform.Modules.Notifications.Senders;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Application;

/// <summary>What happened to the devices of one push dispatch.</summary>
public sealed record PushDeliveryResult(int Delivered, IReadOnlyList<Guid> DeadDevices, int TransientFailures, int OtherFailures, Exception? FirstFailure);

/// <summary>
/// Sends one push to every device of a user. A transient failure (429, 5xx, network, timeout) is retried for that device only, up to
/// two more times (1 s, then 3 s; a 429's Retry-After wins, at most 10 s), so a flaky device never makes the outbox row repeat the
/// push to devices that already got it. The caller throws for an outbox retry only when no device was reached.
/// </summary>
public static class PushDelivery
{
    public const string RetryAfterKey = "RetryAfterSeconds";
    private static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)];
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(10);

    public static bool IsTransient(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: null } => true,   // network failure
        HttpRequestException h => h.StatusCode == HttpStatusCode.TooManyRequests || (int)h.StatusCode >= 500,
        TaskCanceledException or TimeoutException => true,   // HttpClient timeout (the caller's own cancellation is filtered by the caller)
        _ => false,
    };

    public static async Task<PushDeliveryResult> SendToDevicesAsync(
        IPushSender push, IEnumerable<(Guid DeviceId, PushMessage Message)> targets, Func<TimeSpan, CancellationToken, Task> delay,
        ILogger logger, CancellationToken ct)
    {
        int delivered = 0, transient = 0, other = 0;
        var dead = new List<Guid>();
        Exception? first = null;
        foreach (var (deviceId, message) in targets)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await push.SendAsync(message, ct);
                    delivered++;
                    break;
                }
                catch (PushTokenInvalidException)
                {
                    dead.Add(deviceId);   // the provider says the token is dead
                    break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
                {
                    if (IsTransient(ex) && attempt < Backoff.Length)
                    {
                        var wait = Backoff[attempt];
                        if (ex.Data[RetryAfterKey] is double seconds && seconds > 0)
                        {
                            wait = TimeSpan.FromSeconds(Math.Min(seconds, MaxRetryAfter.TotalSeconds));
                        }

                        await delay(wait, ct);
                        continue;
                    }

                    first ??= ex;
                    if (IsTransient(ex)) transient++; else other++;
                    logger.LogWarning("Push {EventCode} could not be delivered to a device ...{TokenTail} ({Error})", message.EventCode, Tail(message.Token), ex.GetType().Name);
                    break;
                }
            }
        }

        return new PushDeliveryResult(delivered, dead, transient, other, first);
    }

    private static string Tail(string token) => token.Length <= 6 ? "***" : token[^6..];
}
