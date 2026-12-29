namespace Platform.Modules.Identity.Application;

/// <summary>Consent fields shared by every sign-up path (architecture 11.5.2). Needed only when the call creates a new account.</summary>
public sealed record ConsentInput(bool AcceptTerms, bool AcceptPrivacy, string? TermsVersion, string? PrivacyVersion, bool MarketingOptIn);

/// <summary>Body of POST /auth/otp/request.</summary>
public sealed record OtpRequestBody(string? Mobile, string? Language);

/// <summary>Response of POST /auth/otp/request. Always the same for known and unknown numbers.</summary>
public sealed record OtpRequestedResponse(int ExpiresInSeconds, int ResendAfterSeconds, int CodeLength);

/// <summary>Body of POST /auth/otp/verify. Consent is read only when the number is new (sign-up).</summary>
public sealed record OtpVerifyBody(
    string? Mobile,
    string? Code,
    string? ClientType,
    string? FullName,
    string? PreferredLanguage,
    bool AcceptTerms,
    bool AcceptPrivacy,
    string? TermsVersion,
    string? PrivacyVersion,
    bool MarketingOptIn);

/// <summary>Body of POST /auth/external/google and /auth/external/apple. <c>Nonce</c> is required for Apple.</summary>
public sealed record ExternalSignInBody(
    string? IdToken,
    string? Nonce,
    string? ClientType,
    string? FullName,
    string? PreferredLanguage,
    bool AcceptTerms,
    bool AcceptPrivacy,
    string? TermsVersion,
    string? PrivacyVersion,
    bool MarketingOptIn);

/// <summary>Body of POST /auth/invitations/accept.</summary>
public sealed record AcceptInvitationBody(
    string? Token,
    string? Password,
    string? ClientType,
    bool AcceptTerms,
    bool AcceptPrivacy,
    string? TermsVersion,
    string? PrivacyVersion);

/// <summary>Body of POST /auth/mfa/send.</summary>
public sealed record MfaSendBody(string? MfaToken, string? Channel);

/// <summary>Body of POST /auth/mfa/verify.</summary>
public sealed record MfaVerifyBody(string? MfaToken, string? Code);

/// <summary>The admin second factor is pending: no tokens yet. <c>MfaToken</c> identifies the challenge.</summary>
public sealed record MfaChallenge(string MfaToken, string Channel, string MaskedTarget, int ExpiresInSeconds, int ResendAfterSeconds)
{
    public bool MfaRequired => true;
}

/// <summary>Either tokens, or (for admins) an MFA challenge.</summary>
public sealed record SignInOutcome(AuthTokens? Tokens, MfaChallenge? Mfa, string ClientType = "WEB");

/// <summary>Body of POST /me/reauth: one of <c>Password</c>, <c>OtpCode</c> (sent by POST /me/reauth/otp) or <c>Provider</c> + <c>IdToken</c> (+ <c>Nonce</c>).</summary>
public sealed record ReauthBody(string? Password, string? Provider, string? IdToken, string? Nonce, string? OtpCode = null);

/// <summary>Body of PATCH /me. Send at least one field. <c>PreferredLanguage</c> is <c>ar</c> or <c>en</c>.</summary>
public sealed record UpdateProfileBody(string? PreferredLanguage, string? FullName);

/// <summary>PDPL right of access: the personal data held about the caller, without secrets.</summary>
public sealed record PersonalDataExport(
    DateTimeOffset GeneratedAt,
    ExportedProfile Profile,
    ExportedSignIn SignIn,
    IReadOnlyList<ExportedConsent> Consents,
    IReadOnlyList<ExportedSecurityEvent> SecurityEvents,
    IReadOnlyList<ExportedProject> Projects);

public sealed record ExportedProfile(
    Guid Id, string FullName, string? Email, bool EmailVerified, string? Mobile, bool MobileConfirmed,
    string PreferredLanguage, string Status, DateTimeOffset CreatedAt, DateTimeOffset? LastSignInAt, IReadOnlyList<string> Roles);

public sealed record ExportedSignIn(bool HasPassword, IReadOnlyList<ExportedLogin> Logins);

public sealed record ExportedLogin(string Provider, string? Email, bool EmailVerified, DateTimeOffset LinkedAt, DateTimeOffset? LastUsedAt);

public sealed record ExportedConsent(string DocumentType, string DocumentVersion, string Language, string Channel, DateTimeOffset AcceptedAt);

public sealed record ExportedSecurityEvent(DateTimeOffset OccurredAt, string EventType, string Outcome, string? Method);

/// <summary>Summary of one of the caller's projects (the full project data is available through the projects API).</summary>
public sealed class ExportedProject
{
    public Guid Id { get; set; }

    public string Reference { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public int ServiceCount { get; set; }
}

public sealed record ReauthResponse(string ReauthToken, int ExpiresInSeconds);

/// <summary>Body of POST /me/logins/{provider}.</summary>
public sealed record LinkLoginBody(string? IdToken, string? Nonce);

public sealed record LoginMethodsResponse(bool Password, string? Mobile, IReadOnlyList<LinkedLogin> Logins);

public sealed record LinkedLogin(string Provider, string? Email, bool EmailVerified, DateTimeOffset LinkedAt);

/// <summary>Settings of Google / Apple sign-in (section "ExternalAuth"). Client IDs are not secrets but come from user-secrets or environment variables; appsettings keeps empty placeholders.</summary>
public sealed class ExternalAuthOptions
{
    public const string SectionName = "ExternalAuth";

    /// <summary>OAuth client IDs accepted as <c>aud</c> of a Google ID token: web, Android and iOS.</summary>
    public string[] GoogleClientIds { get; set; } = [];

    /// <summary>Accepted <c>aud</c> of an Apple ID token: the Services ID (web) and the iOS bundle id.</summary>
    public string[] AppleClientIds { get; set; } = [];

    public string GoogleJwksUrl { get; set; } = "https://www.googleapis.com/oauth2/v3/certs";

    public string AppleJwksUrl { get; set; } = "https://appleid.apple.com/auth/keys";

    /// <summary>How long a downloaded key set is reused. An unknown <c>kid</c> forces one refresh (at most once per minute).</summary>
    public int JwksCacheMinutes { get; set; } = 360;

    public int ClockSkewSeconds { get; set; } = 60;
}
