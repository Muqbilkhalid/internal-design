namespace Platform.SharedKernel;

/// <summary>
/// One email to send. <see cref="Data"/> carries the machine-readable parts (code, link, token) so the development
/// sender can write them to a file for QA and tests; real senders render <see cref="Subject"/> and <see cref="Body"/>.
/// </summary>
public sealed record EmailMessage(
    string To,
    string Template,
    string Language,
    string Subject,
    string Body,
    IReadOnlyDictionary<string, string>? Data = null);

/// <summary>One SMS to send (<see cref="ToE164"/> is a mobile number in E.164 format).</summary>
public sealed record SmsMessage(
    string ToE164,
    string Template,
    string Language,
    string Text,
    IReadOnlyDictionary<string, string>? Data = null);

/// <summary>Sends email. The development implementation writes files; a provider is chosen by the client later.</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>Sends SMS. The development implementation logs and writes files; no provider yet (client decision 2026-12-19).</summary>
public interface ISmsSender
{
    Task SendAsync(SmsMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Read by the Projects module before a project is submitted (FR-01): an account that signed up with an email must
/// have verified it. Accounts without an email (mobile OTP) and Google/Apple accounts (confirmed by the provider) pass.
/// </summary>
public interface IProjectSubmitGuard
{
    Task<bool> CanSubmitAsync(Guid userId, CancellationToken cancellationToken);
}
