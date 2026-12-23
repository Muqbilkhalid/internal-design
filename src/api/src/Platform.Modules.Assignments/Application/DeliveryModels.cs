using Platform.SharedKernel;

namespace Platform.Modules.Assignments.Application;

/// <summary>Body of <c>actions/ask</c> (T-11): the question, 10-1000 characters (it is also the reason of the history row).</summary>
public sealed record AskRequest(string? Question = null, string? Version = null);

/// <summary>Body of <c>actions/reply</c> (T-12): the client's answer, 1-5000 characters.</summary>
public sealed record ReplyRequest(string? Text = null, string? Version = null, IReadOnlyList<Guid>? FileIds = null);

/// <summary>A file attached to a client's reply (purpose <c>info_reply</c>, up to 5).</summary>
public sealed record InfoAttachmentDto(Guid Id, string FileName, string ContentType, long SizeBytes);

/// <summary>Body of <c>POST /services/{id}/deliverables</c>: a file (<c>fileId</c>, purpose DELIVERABLE, clean) or a link (<c>url</c>, https).</summary>
public sealed record AddDeliverableRequest(Guid? FileId = null, string? Url = null, string? Title = null, string? Note = null);

/// <summary>Body of <c>actions/deliver</c> (T-13, T-15): an optional note of up to 2000 characters.</summary>
public sealed record DeliverRequest(string? Note = null, string? Version = null);

/// <summary>Body of <c>POST /admin/services/{id}/revisions</c>: how many extra rounds (1-5) and why (10-1000 characters, audited).</summary>
public sealed record GrantRevisionsRequest(int? Count = null, string? Reason = null, string? Version = null);

/// <summary>Body of <c>POST /client/handovers/approve</c>: up to 50 hand-over services to approve at once.</summary>
public sealed record BatchApproveRequest(IReadOnlyList<Guid>? ServiceIds = null);

/// <summary>Body of <c>POST /services/{id}/rating</c>: 1-5 stars and an optional comment of up to 2000 characters.</summary>
public sealed record RateRequest(int? Stars = null, string? Comment = null);

/// <summary>Body of <c>POST /admin/ratings/{id}/hide-comment</c>: the reason (10-500 characters, audited).</summary>
public sealed record HideCommentRequest(string? Reason = null);

public sealed record DeliverableDto(Guid Id, string Kind, Guid? FileId, string? FileName, string? Url, string Title, string? Note, int SortOrder);

public sealed record DeliveryRoundDto(
    Guid Id,
    int RoundNo,
    string Status,
    Guid FreelancerId,
    string? Note,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset? ReviewedAt,
    string? RevisionComment,
    int? RevisionNo,
    IReadOnlyList<DeliverableDto> Deliverables);

public sealed record InfoRequestDto(Guid Id, string Question, DateTimeOffset AskedAt, string Status, string? Answer, DateTimeOffset? AnsweredAt, IReadOnlyList<InfoAttachmentDto>? Attachments = null);

/// <summary>One result of the batch approval: the new status, or the error code of that service.</summary>
public sealed record BatchApproveItemDto(Guid ServiceId, bool Approved, string? Status, string? ErrorCode);

public sealed record BatchApproveResultDto(IReadOnlyList<BatchApproveItemDto> Items, int Approved, int Failed);

/// <summary>A rating as the admin sees it (never shown to freelancers or clients). A hidden comment comes back as <c>null</c> with <c>commentHidden</c> true.</summary>
public sealed record RatingDto(
    Guid Id,
    Guid ServiceId,
    string ServiceReference,
    Guid FreelancerId,
    string? FreelancerName,
    Guid ClientId,
    int Stars,
    string? Comment,
    bool CommentHidden,
    string? CommentHiddenReason,
    DateTimeOffset CreatedAt);

/// <summary>What the client gets back after rating: the rating exists, nothing else (no average, no freelancer data).</summary>
public sealed record RatingReceiptDto(Guid ServiceId, int Stars, DateTimeOffset CreatedAt);

public static class DeliveryErrors
{
    public static readonly Error NotDeliverable = new("service_not_deliverable", "Files and links can be added and delivered only while the service is in progress or in revision.");
    public static readonly Error DeliverableFrozen = new("deliverable_frozen", "A delivered file or link cannot be changed or removed (FR-47).");
    public static readonly Error NoDeliverables = new("validation_failed", "Add at least one file or link before delivering (BR-16).", new Dictionary<string, string[]> { ["deliverables"] = ["required"] });
    public static readonly Error NotFound = new("not_found", "The record does not exist or is not yours.");
    public static readonly Error NotCompleted = new("service_not_completed", "Only a completed service can be rated.");
    public static readonly Error AlreadyRated = new("already_rated", "This service was rated already; a rating is final (FR-62).");
    public static readonly Error NoComment = new("no_comment", "The rating has no comment to hide.");
    public static readonly Error AlreadyHidden = new("already_hidden", "The comment is hidden already.");
    public static readonly Error NotStarted = new("service_not_started", "Extra revision rounds can be granted only after the work has started and before the service is final.");
}
