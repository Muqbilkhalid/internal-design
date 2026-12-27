using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Text;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Senders;

/// <summary>
/// Settings of the SMTP email sender (section <c>Senders:Email:Smtp</c>). Provider-agnostic: any SMTP relay works.
/// <see cref="Password"/> comes from user-secrets or environment variables only, never from appsettings files.
/// </summary>
public sealed class SmtpEmailOptions
{
    public const string ProviderSetting = "Senders:Email:Provider";
    public const string SectionName = "Senders:Email:Smtp";

    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    /// <summary>StartTls (default), SslOnConnect or None. None is refused in Production.</summary>
    public string Security { get; set; } = "StartTls";
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? FromAddress { get; set; }
    public string FromName { get; set; } = "Masar";
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>The configured socket mode, or null when <see cref="Security"/> is not one of the three names.</summary>
    public SecureSocketOptions? SocketOptions => Security?.Trim().ToLowerInvariant() switch
    {
        "starttls" => SecureSocketOptions.StartTls,
        "sslonconnect" => SecureSocketOptions.SslOnConnect,
        "none" => SecureSocketOptions.None,
        _ => null,
    };

    /// <summary>Returns the names (never the values) of the settings that are missing or wrong.</summary>
    public IReadOnlyList<string> Validate(bool isProduction)
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(Host)) problems.Add($"{SectionName}:Host is required");
        if (string.IsNullOrWhiteSpace(FromAddress) || !MailboxAddress.TryParse(FromAddress, out _)) problems.Add($"{SectionName}:FromAddress must be a valid email address");
        if (Port is < 1 or > 65535) problems.Add($"{SectionName}:Port must be 1-65535");
        if (TimeoutSeconds < 1) problems.Add($"{SectionName}:TimeoutSeconds must be at least 1");
        if (SocketOptions is null) problems.Add($"{SectionName}:Security must be StartTls, SslOnConnect or None");
        else if (SocketOptions == SecureSocketOptions.None && isProduction) problems.Add($"{SectionName}:Security None is not allowed in Production");
        if (!string.IsNullOrEmpty(Username) && string.IsNullOrEmpty(Password)) problems.Add($"{SectionName}:Password is required when Username is set");
        return problems;
    }
}

/// <summary>Sends each email as text/plain UTF-8 over SMTP (one connect, send, disconnect per message). Errors are thrown to the caller.</summary>
public sealed class SmtpEmailSender(IOptions<SmtpEmailOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var o = options.Value;
        var mime = Build(o, message);

        using var client = new SmtpClient { Timeout = checked(o.TimeoutSeconds * 1000) };
        await client.ConnectAsync(o.Host!,o.Port, o.SocketOptions ?? SecureSocketOptions.StartTls, cancellationToken);
        try
        {
            if (!string.IsNullOrEmpty(o.Username))
                await client.AuthenticateAsync(o.Username, o.Password!,cancellationToken);
            await client.SendAsync(mime, cancellationToken);
        }
        finally
        {
            if (client.IsConnected)
            {
                try { await client.DisconnectAsync(true, CancellationToken.None); } catch (Exception) { /* the send result matters, not the goodbye */ }
            }
        }

        // Only the template and the recipient's domain are logged: no address, no body, no codes or links.
        logger.LogInformation("Email {Template} sent to domain {Domain}", message.Template, DomainOf(message.To));
    }

    internal static MimeMessage Build(SmtpEmailOptions o, EmailMessage message)
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(o.FromName, o.FromAddress!));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        var body = new TextPart(TextFormat.Plain) { Text = message.Body, ContentTransferEncoding = ContentEncoding.Base64 };
        body.ContentType.Charset = "utf-8";
        // MimeKit writes Content-* headers from the entity (body part), not from the message.
        if (IsLanguageTag(message.Language)) body.Headers.Add("Content-Language", message.Language);
        mime.Body = body;
        return mime;
    }

    private static bool IsLanguageTag(string? value)
        => !string.IsNullOrEmpty(value) && value.Length <= 12 && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static string DomainOf(string address)
    {
        var at = address.LastIndexOf('@');
        return at >= 0 && at < address.Length - 1 ? address[(at + 1)..] : "unknown";
    }
}

public static class EmailSenderExtensions
{
    /// <summary>True when <c>Senders:Email:Provider</c> is Smtp. Dev (or unset) keeps the host's development/logging sender.</summary>
    public static bool UsesSmtp(IConfiguration configuration)
        => string.Equals(configuration[SmtpEmailOptions.ProviderSetting], "Smtp", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Registers the SMTP sender. Throws at startup, naming the settings (never their values), when it is not configured properly.
    /// </summary>
    public static IServiceCollection AddSmtpEmailSender(this IServiceCollection services, IConfiguration configuration, bool isProduction)
    {
        var o = new SmtpEmailOptions();
        configuration.GetSection(SmtpEmailOptions.SectionName).Bind(o);
        var problems = o.Validate(isProduction);
        if (problems.Count > 0)
            throw new InvalidOperationException($"{SmtpEmailOptions.ProviderSetting}=Smtp but the SMTP settings are invalid: {string.Join("; ", problems)}.");
        services.Configure<SmtpEmailOptions>(configuration.GetSection(SmtpEmailOptions.SectionName));
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        return services;
    }
}
