namespace Platform.Modules.Identity.Domain;

/// <summary>Table <c>users</c> (only the columns the sign-in flows need).</summary>
public sealed class AppUser
{
    public Guid Id { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string NormalizedUserName { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? NormalizedEmail { get; set; }

    public bool EmailConfirmed { get; set; }

    public string? MobileE164 { get; set; }

    public bool MobileConfirmed { get; set; }

    public string? PasswordHash { get; set; }

    public string? SecurityStamp { get; set; }

    public bool TwoFactorEnabled { get; set; }

    public bool LockoutEnabled { get; set; } = true;

    public DateTimeOffset? LockoutEnd { get; set; }

    public int AccessFailedCount { get; set; }

    public string PreferredLanguage { get; set; } = "AR";

    public string Status { get; set; } = UserStatus.Active;

    public DateTimeOffset? LastSignInAt { get; set; }

    public DateTimeOffset? StatusChangedAt { get; set; }

    public Guid? StatusChangedBy { get; set; }

    public string? StatusReason { get; set; }

    /// <summary>Set when an admin created the account and sent an invitation (freelancers, admins).</summary>
    public DateTimeOffset? InvitedAt { get; set; }

    /// <summary>Set when the personal data was removed (status DELETED).</summary>
    public DateTimeOffset? AnonymizedAt { get; set; }

    /// <summary>p11 (CR-3): codes in a row that ended with all tries wrong; a correct code resets it.</summary>
    public int ConsecutiveFailedCodes { get; set; }

    /// <summary>p11 (CR-3): the code lock ends then (null = not locked by failed codes).</summary>
    public DateTimeOffset? LockedUntil { get; set; }

    /// <summary>p11 (CR-3): short reason code of the lock, shown to the user and the admin.</summary>
    public string? LockReason { get; set; }

    public DateTimeOffset? LockedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; set; }
}

public static class UserStatus
{
    public const string Active = "ACTIVE";
    public const string Deactivated = "DEACTIVATED";
    public const string Deleted = "DELETED";
}

/// <summary>Table <c>role_grants</c>: roles are grants, not Identity roles (NFR-15).</summary>
public sealed class RoleGrant
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>CLIENT, FREELANCER or ADMIN.</summary>
    public string Role { get; set; } = string.Empty;

    public DateTimeOffset GrantedAt { get; set; }

    public Guid? GrantedBy { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public uint Version { get; set; }
}

/// <summary>Table <c>refresh_tokens</c>: opaque token stored as a SHA-256 hash, rotated on every use.</summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid FamilyId { get; set; }

    public byte[] TokenHash { get; set; } = [];

    public string ClientType { get; set; } = "WEB";

    public string[] AuthMethods { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public string? RevokedReason { get; set; }

    public Guid? ReplacedById { get; set; }

    public uint Version { get; set; }
}

/// <summary>Table <c>consents</c> (PDPL consent record, insert only).</summary>
public sealed class Consent
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string DocumentType { get; set; } = string.Empty;

    public string DocumentVersion { get; set; } = string.Empty;

    public string Language { get; set; } = "AR";

    public string Channel { get; set; } = "WEB";

    public DateTimeOffset AcceptedAt { get; set; }
}

/// <summary>Table <c>user_action_tokens</c>: single-use hashed tokens (email verification, password reset, invitation).</summary>
public sealed class UserActionToken
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>EMAIL_VERIFICATION, PASSWORD_RESET or INVITATION.</summary>
    public string Purpose { get; set; } = string.Empty;

    public byte[] TokenHash { get; set; } = [];

    public byte[]? CodeHash { get; set; }

    public short Attempts { get; set; }

    /// <summary>Wrong code entries allowed for this token (p11: from the settings when it was created).</summary>
    public short MaxAttempts { get; set; } = 3;

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? ConsumedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }
}

public static class ActionPurposes
{
    public const string EmailVerification = "EMAIL_VERIFICATION";
    public const string PasswordReset = "PASSWORD_RESET";
    public const string Invitation = "INVITATION";
}

/// <summary>Table <c>security_events</c> (append only).
public sealed class SecurityEvent
{
    public Guid Id { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public string EventType { get; set; } = string.Empty;

    public string Outcome { get; set; } = string.Empty;

    public Guid? UserId { get; set; }

    public string? Method { get; set; }

    public string? FailureReason { get; set; }
}
