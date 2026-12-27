namespace Platform.SharedKernel;

/// <summary>
/// Raises a notification event (N-01..N-22) into the outbox. The row is added to the caller's unit of work, so it is saved with
/// the business change (or not at all) and read after the commit by the notification dispatcher (NFR-17). Never throws for a
/// business reason; <paramref name="payload"/> holds ids and codes only (no text, no contact data, DBA-13).
/// </summary>
public interface IDomainEvents
{
    void Raise(string eventCode, string aggregateType, Guid aggregateId, IReadOnlyDictionary<string, string?> payload);
}

/// <summary>
/// One push notification for a device. A data message: the event code and ids only, no personal data and no text; the app
/// builds the visible text in the user's language from the event code (FR-57).
/// </summary>
public sealed record PushMessage(string Token, string Platform, string EventCode, IReadOnlyDictionary<string, string> Data, string? CollapseId = null);

/// <summary>Sends push notifications to the client mobile app. The development implementation writes files; a provider (FCM) is chosen later.</summary>
public interface IPushSender
{
    Task SendAsync(PushMessage message, CancellationToken cancellationToken);
}
