namespace Platform.Modules.Identity.Application;

/// <summary>Body of POST /auth/register/email. The consent fields follow architecture section 11.5.2.</summary>
public sealed record RegisterEmailRequest(
    string? FullName,
    string? Email,
    string? Password,
    string? PreferredLanguage,
    string? ClientType,
    bool AcceptTerms,
    bool AcceptPrivacy,
    string? TermsVersion,
    string? PrivacyVersion,
    bool MarketingOptIn);

public sealed record LoginEmailRequest(string? Email, string? Password, string? ClientType);

/// <summary>Body of POST /auth/refresh and /auth/logout. Web clients leave it empty: the refresh token is in the HttpOnly cookie.</summary>
public sealed record RefreshRequest(string? RefreshToken);

/// <summary><c>RefreshToken</c> is null (and omitted from the JSON) when it was set as the HttpOnly cookie for a web client.</summary>
public sealed record AuthTokens(
    string AccessToken,
    int ExpiresIn,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? RefreshToken,
    string TokenType = "Bearer");

/// <summary><c>EmailConfirmed</c> is the old name of <c>EmailVerified</c> (kept for B0 clients; remove after the clients move).</summary>
public sealed record MeResponse(
    Guid Id,
    string FullName,
    string? Email,
    bool EmailConfirmed,
    bool EmailVerified,
    string PreferredLanguage,
    string Status,
    IReadOnlyList<string> Roles);

public sealed record ClientListItem(Guid Id, string FullName, string? Email, string? Mobile, string Status, DateTimeOffset CreatedAt, DateTimeOffset? LastSignInAt);

/// <summary>Settings of the access token (section "Jwt"). The private key comes from user-secrets or an environment variable.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "https://api.platform.sa";

    public string Audience { get; set; } = "platform-clients";

    /// <summary>Base64 of the PKCS#8 DER private key (ES256, P-256). Generate with <c>DbTool gen-jwt-key</c>.</summary>
    public string PrivateKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 30;

    /// <summary>UAT-14: a refresh token used again within this many seconds of its rotation (a page reload aborted the
    /// response that carried the new cookie, or two tabs refreshed together) gets a new pair in the same family instead
    /// of revoking the family. Later reuse is still treated as theft. 0 turns the grace off.</summary>
    public int RefreshReuseGraceSeconds { get; set; } = 30;

    public int MaxFailedAttempts { get; set; } = 5;

    public int LockoutMinutes { get; set; } = 15;
}
