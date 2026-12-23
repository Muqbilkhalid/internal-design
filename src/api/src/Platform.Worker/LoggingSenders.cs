using Platform.SharedKernel;

namespace Platform.Worker;

/// <summary>Placeholder email and push senders for the Worker: they only log (no addresses, no text). The cloud providers replace them.</summary>
public sealed class LoggingSenders(ILogger<LoggingSenders> logger) : IEmailSender, IPushSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        logger.LogWarning("No email provider configured: {Template} ({Language}) not delivered", message.Template, message.Language);
        return Task.CompletedTask;
    }

    public Task SendAsync(PushMessage message, CancellationToken cancellationToken)
    {
        logger.LogWarning("No push provider configured: {EventCode} not delivered", message.EventCode);
        return Task.CompletedTask;
    }
}
