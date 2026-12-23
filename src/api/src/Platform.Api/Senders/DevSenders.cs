using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Platform.SharedKernel;

namespace Platform.Api.Senders;

/// <summary>
/// Settings of the development senders (section "Senders"). <see cref="OutboxPath"/> is the folder where "sent"
/// messages are written; it defaults to <c>%LOCALAPPDATA%\Platform\dev-outbox</c>, outside the repository.
/// </summary>
public sealed class SendersOptions
{
    public const string SectionName = "Senders";

    public string? OutboxPath { get; set; }

    public string ResolveOutbox()
        => string.IsNullOrWhiteSpace(OutboxPath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Platform", "dev-outbox")
            : OutboxPath;
}

internal static class OutboxFiles
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Write(string folder, string recipient, string extension, string content)
    {
        Directory.CreateDirectory(folder);
        var safe = new string(recipient.Select(c => char.IsLetterOrDigit(c) || c is '@' or '.' or '+' or '-' ? c : '_').ToArray());
        var path = Path.Combine(folder, $"{DateTime.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid().ToString("N")[..8]}-{safe}{extension}");
        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }

    public static string ToJson(object value) => JsonSerializer.Serialize(value, Json);
}

/// <summary>Development email sender: writes <c>.json</c> (structured, with the code and link) and <c>.eml</c> files to <c>{outbox}/email</c>.</summary>
public sealed class DevEmailSender(IOptions<SendersOptions> options, ILogger<DevEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var folder = Path.Combine(options.Value.ResolveOutbox(), "email");
        var json = OutboxFiles.Write(folder, message.To, ".json", OutboxFiles.ToJson(message));
        var eml = $"To: {message.To}\r\nSubject: =?utf-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(message.Subject))}?=\r\n"
            + "MIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n"
            + Convert.ToBase64String(Encoding.UTF8.GetBytes(message.Body), Base64FormattingOptions.InsertLineBreaks);
        OutboxFiles.Write(folder, message.To, ".eml", eml);
        logger.LogInformation("DEV email {Template} to {To} written to {File}", message.Template, message.To, json);
        return Task.CompletedTask;
    }
}

/// <summary>Development push sender: writes a <c>.json</c> file (token, event code, ids) to <c>{outbox}/push</c>. A real provider (FCM) replaces it later.</summary>
public sealed class DevPushSender(IOptions<SendersOptions> options, ILogger<DevPushSender> logger) : IPushSender
{
    public Task SendAsync(PushMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var file = OutboxFiles.Write(Path.Combine(options.Value.ResolveOutbox(), "push"), message.Platform, ".json", OutboxFiles.ToJson(message));
        logger.LogInformation("DEV push {EventCode} ({File})", message.EventCode, file);
        return Task.CompletedTask;
    }
}

/// <summary>Development SMS sender: logs the message and writes a <c>.json</c> file to <c>{outbox}/sms</c>.</summary>
public sealed class DevSmsSender(IOptions<SendersOptions> options, ILogger<DevSmsSender> logger) : ISmsSender
{
    public Task SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var file = OutboxFiles.Write(Path.Combine(options.Value.ResolveOutbox(), "sms"), message.ToE164, ".json", OutboxFiles.ToJson(message));
        logger.LogInformation("DEV SMS {Template} to {To}: {Text} ({File})", message.Template, message.ToE164, message.Text, file);
        return Task.CompletedTask;
    }
}
