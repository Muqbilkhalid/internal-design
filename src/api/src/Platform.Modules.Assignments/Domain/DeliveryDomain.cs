namespace Platform.Modules.Assignments.Domain;

/// <summary>Table <c>delivery_rounds</c>: one delivery of a service (a DRAFT is the freelancer's work in progress; it is frozen when delivered).</summary>
public sealed class DeliveryRound
{
    public Guid Id { get; set; }

    public Guid ProjectServiceId { get; set; }

    public short RoundNo { get; set; }

    public string Status { get; set; } = DeliveryRoundStatuses.Draft;

    /// <summary>Who prepared the round; stays after a reassignment (BR-27).</summary>
    public Guid FreelancerId { get; set; }

    public string? DeliveryNote { get; set; }

    public DateTimeOffset? DeliveredAt { get; set; }

    public Guid? DeliveredBy { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    public Guid? ReviewedBy { get; set; }

    public string? RevisionComment { get; set; }

    public short? RevisionNo { get; set; }
}

public static class DeliveryRoundStatuses
{
    public const string Draft = "DRAFT";
    public const string Delivered = "DELIVERED";
    public const string Accepted = "ACCEPTED";
    public const string RevisionRequested = "REVISION_REQUESTED";
}

/// <summary>Table <c>deliverables</c>: a file or a link inside a round. Frozen by a database trigger once the round is delivered (FR-47).</summary>
public sealed class Deliverable
{
    public Guid Id { get; set; }

    public Guid DeliveryRoundId { get; set; }

    public Guid ProjectServiceId { get; set; }

    /// <summary>FILE or LINK.</summary>
    public string Kind { get; set; } = "LINK";

    public Guid? FileId { get; set; }

    public string? Url { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Note { get; set; }

    public short SortOrder { get; set; }
}

/// <summary>Table <c>service_info_requests</c>: a question of the freelancer and the client's reply (T-11, T-12).</summary>
public sealed class ServiceInfoRequest
{
    public Guid Id { get; set; }

    public Guid ProjectServiceId { get; set; }

    public Guid AskedBy { get; set; }

    public string Question { get; set; } = string.Empty;

    public DateTimeOffset AskedAt { get; set; }

    /// <summary>OPEN, ANSWERED or CLOSED.</summary>
    public string Status { get; set; } = "OPEN";

    public string? Answer { get; set; }

    public Guid? AnsweredBy { get; set; }

    public DateTimeOffset? AnsweredAt { get; set; }
}

/// <summary>Table <c>info_request_attachments</c>: a file attached to the client's reply (P6M1-3).</summary>
public sealed class InfoRequestAttachment
{
    public Guid InfoRequestId { get; set; }

    public Guid FileId { get; set; }
}

/// <summary>Table <c>ratings</c>: one per completed service, final; read by admins only (OQ-5).</summary>
public sealed class Rating
{
    public Guid Id { get; set; }

    public Guid ProjectServiceId { get; set; }

    public Guid ProjectId { get; set; }

    public Guid FreelancerId { get; set; }

    public Guid ClientId { get; set; }

    public short Stars { get; set; }

    public string? Comment { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool CommentHidden { get; set; }

    public DateTimeOffset? CommentHiddenAt { get; set; }

    public Guid? CommentHiddenBy { get; set; }

    public string? CommentHiddenReason { get; set; }
}
