using Platform.SharedKernel;

namespace Platform.Modules.Chat.Domain;

/// <summary>Table <c>conversations</c>: the one chat of a submitted project (FR-53).</summary>
public sealed class Conversation
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public long LastMessageSeq { get; set; }

    public DateTimeOffset? LastMessageAt { get; set; }
}

/// <summary>Table <c>chat_messages</c>: immutable except for hiding (trigger trg_chat_messages_immutable).</summary>
public sealed class ChatMessage
{
    public Guid Id { get; set; }

    public Guid ConversationId { get; set; }

    public long Seq { get; set; }

    public Guid SenderUserId { get; set; }

    public string SenderRole { get; set; } = ChatSenderRoles.Client;

    public string? Body { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsHidden { get; set; }

    public DateTimeOffset? HiddenAt { get; set; }

    public Guid? HiddenBy { get; set; }

    public string? HiddenReason { get; set; }
}

/// <summary>Table <c>chat_message_attachments</c>.</summary>
public sealed class ChatMessageAttachment
{
    public Guid MessageId { get; set; }

    public Guid FileId { get; set; }

    public short SortOrder { get; set; }
}

/// <summary>Table <c>chat_read_markers</c>: the last message the user has read (FR-55).</summary>
public sealed class ChatReadMarker
{
    public Guid ConversationId { get; set; }

    public Guid UserId { get; set; }

    public long LastReadSeq { get; set; }

    public DateTimeOffset? LastReadAt { get; set; }

    /// <summary>Highest seq already included in an email digest (N-19, used by the jobs of M1 t3).</summary>
    public long DigestNotifiedSeq { get; set; }
}

public static class ChatSenderRoles
{
    public const string Client = "CLIENT";
    public const string Freelancer = "FREELANCER";
    public const string Admin = "ADMIN";

    /// <summary>The chat role of a caller: an admin counts as ADMIN, then FREELANCER, then CLIENT.</summary>
    public static string For(CurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.IsInRole(Roles.Admin) ? Admin : user.IsInRole(Roles.Freelancer) ? Freelancer : Client;
    }
}

public static class ChatLimits
{
    public const int MaxBodyLength = 4000;
    public const int MaxAttachments = 10;
    public const int MinHideReason = 5;
    public const int MaxHideReason = 500;
    public const int DefaultPageSize = 30;
    public const int MaxPageSize = 100;
}

public static class ChatErrors
{
    public static readonly Error NotFound = new("not_found", "The chat does not exist or you cannot access it.");
    public static readonly Error MessageNotFound = new("not_found", "The message does not exist or you cannot access it.");
    public static readonly Error ReadOnly = new("chat_read_only", "You can read the earlier messages of this project but not write in its chat.");
    public static readonly Error AlreadyHidden = new("already_hidden", "The message is already hidden.");

    public static Error Invalid(string field, string rule) => new("validation_failed", "One or more fields are invalid.",
        new Dictionary<string, string[]> { [field] = [rule] });
}

/// <summary>Business rules that need no database (unit-tested).</summary>
public static class ChatRules
{
    /// <summary>Trimmed body or null when empty.</summary>
    public static string? CleanBody(string? body)
    {
        var text = body?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>The validation error of a new message, or null: a body of 1..4000 characters and/or 1..10 distinct attachments.</summary>
    public static Error? ValidateNewMessage(string? cleanBody, IReadOnlyCollection<Guid> fileIds)
    {
        ArgumentNullException.ThrowIfNull(fileIds);
        if (cleanBody is { Length: > ChatLimits.MaxBodyLength })
        {
            return ChatErrors.Invalid("body", "max_4000");
        }

        if (cleanBody is null && fileIds.Count == 0)
        {
            return new Error("body_or_attachment_required", "Write a message or attach a file.",
                new Dictionary<string, string[]> { ["body"] = ["body_or_attachment_required"] });
        }

        if (fileIds.Count > ChatLimits.MaxAttachments)
        {
            return ChatErrors.Invalid("fileIds", "max_10");
        }

        return null;
    }

    /// <summary>The reason of a hide: 5..500 characters after trimming, else null.</summary>
    public static string? CleanHideReason(string? reason)
    {
        var text = reason?.Trim();
        return text is { Length: >= ChatLimits.MinHideReason and <= ChatLimits.MaxHideReason } ? text : null;
    }

    /// <summary>The list preview: the first 80 characters of the text, "📎" when only files, empty when hidden (contract G2).</summary>
    public static string Preview(string? body, bool hasAttachments, bool hidden)
        => hidden ? string.Empty : body is { Length: > 0 } ? (body.Length <= 80 ? body : body[..80]) : hasAttachments ? "📎" : string.Empty;
}
