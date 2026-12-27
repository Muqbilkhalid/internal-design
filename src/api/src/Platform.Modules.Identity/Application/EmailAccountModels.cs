namespace Platform.Modules.Identity.Application;

/// <summary>Body of POST /auth/verify-email: either the link <c>token</c>, or the <c>email</c> with the 6-digit <c>code</c>.</summary>
/// <remarks>p8 M7: with <c>email</c> + <c>code</c> and a <c>clientType</c> (web|mobile) a client account is also signed in
/// (the response is the token pair, like a sign-in). The link <c>token</c> never signs in (it may be opened on another device).</remarks>
public sealed record VerifyEmailRequest(string? Token, string? Email, string? Code, string? ClientType = null);

/// <summary>Body of POST /auth/verify-email/change-email: corrects the email of a sign-up that is not verified yet.
/// The current email and password prove it is the person who signed up; a new code goes to <c>newEmail</c>.</summary>
public sealed record ChangeSignUpEmailRequest(string? Email, string? Password, string? NewEmail);

/// <summary>Response of POST /auth/register/email (p8 M7): no tokens until the email is verified with the 6-digit code.</summary>
public sealed record RegisterResponse(bool VerificationRequired, string Email);

/// <summary>Body of POST /auth/verify-email/resend and POST /auth/password/forgot.</summary>
public sealed record EmailOnlyRequest(string? Email);

/// <summary>Body of POST /auth/password/reset.</summary>
public sealed record ResetPasswordRequest(string? Token, string? NewPassword);

/// <summary>Settings of the account flows (section "Auth"). No secrets here.</summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>Base URL of the web app, used to build the links in emails (<c>{WebBaseUrl}/auth/verify-email?token=</c>).</summary>
    public string WebBaseUrl { get; set; } = "http://localhost:5180";

    /// <summary>Life of an email verification link/code.</summary>
    public int EmailVerificationHours { get; set; } = 24;

    /// <summary>p8 M7 (client decision 2026-12-27): an email/password sign-up that is still not verified after this many
    /// days is closed and anonymized by the Worker (audited ACCOUNT_DELETED / unverified_expired). 0 turns the job off.</summary>
    public int UnverifiedAccountDays { get; set; } = 7;

    /// <summary>Life of a password reset link.</summary>
    public int PasswordResetMinutes { get; set; } = 60;

    /// <summary>Wrong code entries allowed per token before it is dead (ERD: max 5).</summary>
    public int CodeMaxAttempts { get; set; } = 5;

    /// <summary>Minimum seconds between two emails of the same kind to the same account (contract G3: 60 s).</summary>
    public int ResendGapSeconds { get; set; } = 60;

    /// <summary>Emails of the same kind per account per 24 hours (contract G3: 5).</summary>
    public int ResendPerDay { get; set; } = 5;

    /// <summary>Name of the refresh-token cookie (web clients).</summary>
    public string RefreshCookieName { get; set; } = "rt";

    /// <summary>Life of a mobile sign-in code (SMS).</summary>
    public int OtpMinutes { get; set; } = 5;

    /// <summary>Wrong entries allowed per mobile code.</summary>
    public int OtpMaxAttempts { get; set; } = 5;

    /// <summary>Minimum seconds between two codes to the same number (also used for the admin second factor).</summary>
    public int OtpResendGapSeconds { get; set; } = 60;

    /// <summary>Codes per number per 24 hours.</summary>
    public int OtpPerDay { get; set; } = 5;

    /// <summary>Life of an admin second-factor code (email).</summary>
    public int MfaMinutes { get; set; } = 10;

    /// <summary>Life of the re-authentication token that unlocks link/unlink (contract G9: 300 s).</summary>
    public int ReauthSeconds { get; set; } = 300;

    /// <summary>Optional pepper for the 6-digit code hash. Empty: derived from the JWT private key. Set in user-secrets / environment.</summary>
    public string CodePepper { get; set; } = string.Empty;
}
