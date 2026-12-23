namespace Platform.Modules.Chat.Application;

/// <summary>A file attached to a message (read it through <c>/files/{id}/url</c>).</summary>
public sealed record ChatAttachmentDto(Guid FileId, string Name, string ContentType, long SizeBytes);

/// <summary>
/// One message. For people other than admins a hidden message has <c>isHidden = true</c> and no text or attachments;
/// admins also get the hide reason. <c>senderName</c> is null when the viewer may not see it (an offered freelancer before they
/// accept, or another freelancer: BR-27).
/// </summary>
public sealed record ChatMessageDto(
    Guid Id,
    long Seq,
    Guid SenderId,
    string? SenderName,
    string SenderRole,
    string? Body,
    IReadOnlyList<ChatAttachmentDto> Attachments,
    DateTimeOffset CreatedAt,
    bool IsHidden,
    string? HiddenReason,
    DateTimeOffset? HiddenAt,
    Guid ProjectId);

/// <summary>A page of messages, newest first. <c>nextBefore</c> is the cursor for the next (older) page, null at the end.</summary>
public sealed record ChatPageDto(IReadOnlyList<ChatMessageDto> Items, long? NextBefore, int Unread, bool CanWrite);

public sealed record SendMessageRequest(string? Body, IReadOnlyList<Guid>? FileIds);

/// <summary><c>messageId</c> null means "everything up to the latest message".</summary>
public sealed record MarkReadRequest(Guid? MessageId);

public sealed record HideMessageRequest(string? Reason);

public sealed record ChatUnreadDto(Guid ProjectId, long LastReadSeq, int Unread);

public sealed record ChatUnreadItemDto(Guid ProjectId, string ProjectReference, string ProjectTitle, int Unread, DateTimeOffset? LastMessageAt);

/// <summary>"My chats" with unread messages, newest activity first (the inbox badge).</summary>
public sealed record MyChatsUnreadDto(int TotalUnread, IReadOnlyList<ChatUnreadItemDto> Items);

/// <summary>Raised after a message was saved. The real-time hub (t2) and the notifications (N-19) plug in here.</summary>
public sealed record ChatMessageCreated(
    Guid MessageId, Guid ConversationId, Guid ProjectId, long Seq, Guid SenderUserId, string SenderRole, bool HasBody, int AttachmentCount, DateTimeOffset CreatedAt);

/// <summary>Raised after an admin hid a message.</summary>
public sealed record ChatMessageHidden(Guid MessageId, Guid ConversationId, Guid ProjectId, Guid HiddenBy, DateTimeOffset HiddenAt);

/// <summary>Raised after a user moved their read marker.</summary>
public sealed record ChatMessagesRead(Guid ProjectId, Guid UserId, long LastReadSeq, int Unread);

/// <summary>What one participant gets pushed for a message: their own view of it and their new unread counter.</summary>
public sealed record ChatRecipientView(Guid UserId, ChatMessageDto Message, int Unread);

/// <summary>The hook for everything that reacts to chat changes. The default implementation does nothing; a failure never fails the request.</summary>
public interface IChatEvents
{
    Task MessageCreatedAsync(ChatMessageCreated message, CancellationToken cancellationToken);

    Task MessageHiddenAsync(ChatMessageHidden message, CancellationToken cancellationToken);

    Task MessagesReadAsync(ChatMessagesRead read, CancellationToken cancellationToken);
}

public sealed class NoOpChatEvents : IChatEvents
{
    public Task MessageCreatedAsync(ChatMessageCreated message, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task MessageHiddenAsync(ChatMessageHidden message, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task MessagesReadAsync(ChatMessagesRead read, CancellationToken cancellationToken) => Task.CompletedTask;
}
