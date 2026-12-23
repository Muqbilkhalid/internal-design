namespace Platform.Modules.Assignments.Domain;

/// <summary>Table <c>service_assignments</c>: one offer / assignment of a service to a freelancer (at most one open per service).</summary>
public sealed class ServiceAssignment
{
    public Guid Id { get; set; }

    public Guid ProjectServiceId { get; set; }

    public Guid ProjectId { get; set; }

    public Guid FreelancerId { get; set; }

    public string AssignmentType { get; set; } = AssignmentTypes.AdminAssignment;

    public Guid? PreviousFreelancerId { get; set; }

    public Guid? OfferedBy { get; set; }

    public DateTimeOffset OfferedAt { get; set; }

    public string State { get; set; } = AssignmentStates.Offered;

    public DateTimeOffset? RespondedAt { get; set; }

    public string? DeclineReason { get; set; }

    public DateTimeOffset? ClientRespondedAt { get; set; }

    public string? ClientDeclineReason { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    public string? EndReason { get; set; }

    public DateTimeOffset? LastReminderAt { get; set; }
}

/// <summary>Table <c>assignment_history</c> (append-only): every offer, acceptance, decline, withdrawal and completion.</summary>
public sealed class AssignmentHistory
{
    public Guid Id { get; set; }

    public long Seq { get; set; }

    public Guid AssignmentId { get; set; }

    public Guid ProjectServiceId { get; set; }

    public Guid ProjectId { get; set; }

    public string EventType { get; set; } = string.Empty;

    public string AssignmentType { get; set; } = string.Empty;

    public Guid? FromFreelancerId { get; set; }

    public Guid ToFreelancerId { get; set; }

    public string ActorType { get; set; } = "USER";

    public Guid? ActorUserId { get; set; }

    public string? ActorRole { get; set; }

    public string? Reason { get; set; }

    public string? TriggerEvent { get; set; }

    public Guid? StatusHistoryId { get; set; }

    public string? CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }
}

public static class AssignmentTypes
{
    public const string AdminAssignment = "ADMIN_ASSIGNMENT";
    public const string HandoverOffer = "HANDOVER_OFFER";
    public const string Reassignment = "REASSIGNMENT";
}

public static class AssignmentStates
{
    public const string Offered = "OFFERED";
    public const string AwaitingClientApproval = "AWAITING_CLIENT_APPROVAL";
    public const string Active = "ACTIVE";
    public const string Completed = "COMPLETED";
    public const string Declined = "DECLINED";
    public const string ClientDeclined = "CLIENT_DECLINED";
    public const string Withdrawn = "WITHDRAWN";
}
