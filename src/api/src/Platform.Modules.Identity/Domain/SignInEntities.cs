namespace Platform.Modules.Identity.Domain;

/// <summary>Table <c>otp_requests</c>: one-time codes by SMS (mobile sign-in) or email (admin second factor). Only the hash is stored.</summary>
public sealed class OtpRequest
{
    public Guid Id { get; set; }

    public Guid? UserId { get; set; }

    /// <summary>SIGN_IN, MFA or VERIFY_MOBILE.</summary>
    public string Purpose { get; set; } = string.Empty;

    /// <summary>SMS or EMAIL.</summary>
    public string Channel { get; set; } = string.Empty;

    /// <summary>E.164 mobile number or email address the code was sent to.</summary>
    public string Destination { get; set; } = string.Empty;

    public byte[] CodeHash { get; set; } = [];

    public short Attempts { get; set; }

    /// <summary>Wrong tries allowed for this code, fixed at creation from the settings (default 3).</summary>
    public short MaxAttempts { get; set; } = 3;

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? ConsumedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>MFA only: the first factor already passed (pwd, otp, google, apple); it goes into the <c>amr</c> claim.</summary>
    public string? FirstFactor { get; set; }

    /// <summary>MFA only: WEB or MOBILE, so the refresh token is shaped like the first step.</summary>
    public string? ClientType { get; set; }
}

/// <summary>Table <c>external_logins</c>: a Google or Apple identity linked to a user (key = the provider's <c>sub</c>).</summary>
public sealed class ExternalLogin
{
    public string LoginProvider { get; set; } = string.Empty;

    public string ProviderKey { get; set; } = string.Empty;

    public Guid UserId { get; set; }

    public string? ProviderEmail { get; set; }

    public bool ProviderEmailVerified { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? LastUsedAt { get; set; }
}

public static class ExternalProviders
{
    public const string Google = "GOOGLE";
    public const string Apple = "APPLE";
}
