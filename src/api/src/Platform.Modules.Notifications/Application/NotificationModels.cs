using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Application;

/// <summary>Where a notification leads: the entity and a route hint for the web app (the mobile app maps the ids itself).</summary>
public sealed record NotificationLinkDto(string EntityType, Guid? ProjectId, Guid? ServiceId, string Route);

/// <summary>One in-app notification, rendered in the caller's current language (FR-60).</summary>
public sealed record NotificationDto(Guid Id, string EventCode, string Title, string Body, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, bool IsRead, NotificationLinkDto Link);

public sealed record UnreadCountDto(int Unread);

public sealed record MarkedReadDto(int Marked, int Unread);

/// <summary>Registers a push token. <c>platform</c> is <c>android</c> or <c>ios</c>.</summary>
public sealed record RegisterDeviceRequest(string? Token, string? Platform, string? AppVersion);

public sealed record DeviceDto(Guid Id, string Platform, string? AppVersion, DateTimeOffset LastSeenAt);

public sealed record PreferenceDto(string Category, string Channel, bool Enabled);

public sealed record NotificationPreferencesDto(IReadOnlyList<PreferenceDto> Items);

public sealed record UpdatePreferencesRequest(IReadOnlyList<PreferenceDto>? Items);

/// <summary>Pushes "the unread counter changed" to the user's open connections (SignalR event <c>unreadNotifications</c>).</summary>
public interface INotificationRealtime
{
    Task UnreadChangedAsync(Guid userId, int unread, CancellationToken cancellationToken);
}

public sealed class NoOpNotificationRealtime : INotificationRealtime
{
    public Task UnreadChangedAsync(Guid userId, int unread, CancellationToken cancellationToken) => Task.CompletedTask;
}

public static class NotificationErrors
{
    public static readonly Error NotFound = new("not_found", "The notification does not exist.");

    public static Error Invalid(string field, string rule) => new("validation_failed", "One or more fields are invalid.",
        new Dictionary<string, string[]> { [field] = [rule] });
}
