namespace Platform.Modules.Notifications.Domain;

/// <summary>Table <c>notifications</c>: the in-app inbox (FR-58). <see cref="Params"/> holds ids and codes only; text is rendered when read (FR-60).</summary>
public sealed class Notification
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string EventCode { get; set; } = string.Empty;

    public string TemplateKey { get; set; } = string.Empty;

    /// <summary>jsonb: variant, projectId, serviceId (and freelancerId for N-03 only).</summary>
    public string Params { get; set; } = "{}";

    public Guid? ProjectId { get; set; }

    public Guid? ProjectServiceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>Table <c>notification_dispatches</c>: one email or push to send to one recipient (retries, idempotency).</summary>
public sealed class NotificationDispatch
{
    public Guid Id { get; set; }

    public Guid OutboxMessageId { get; set; }

    public Guid RecipientUserId { get; set; }

    /// <summary>IN_APP, EMAIL, PUSH or SMS.</summary>
    public string Channel { get; set; } = string.Empty;

    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>PENDING, SENDING, SENT, FAILED, DEAD, SKIPPED (preference off, no address, no device).</summary>
    public string Status { get; set; } = DispatchStatuses.Pending;

    public short Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public string? ProviderMessageId { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public static class DispatchStatuses
{
    public const string Pending = "PENDING";
    public const string Sending = "SENDING";
    public const string Sent = "SENT";
    public const string Failed = "FAILED";
    public const string Dead = "DEAD";
    public const string Skipped = "SKIPPED";
}

public static class DispatchChannels
{
    public const string InApp = "IN_APP";
    public const string Email = "EMAIL";
    public const string Push = "PUSH";
}

/// <summary>Table <c>notification_preferences</c> (FR-59): only the categories that may be turned off (CHAT_MESSAGES, REMINDERS), only for EMAIL.</summary>
public sealed class NotificationPreference
{
    public Guid UserId { get; set; }

    public string Category { get; set; } = string.Empty;

    public string Channel { get; set; } = "EMAIL";

    public bool Enabled { get; set; } = true;

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Table <c>user_devices</c>: a push token of a client's mobile app. A token belongs to the last user who registered it.</summary>
public sealed class UserDevice
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>ANDROID or IOS (WEB is reserved).</summary>
    public string Platform { get; set; } = string.Empty;

    public string PushToken { get; set; } = string.Empty;

    public string? AppVersion { get; set; }

    public string? Language { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset LastSeenAt { get; set; }

    public DateTimeOffset? DisabledAt { get; set; }
}
