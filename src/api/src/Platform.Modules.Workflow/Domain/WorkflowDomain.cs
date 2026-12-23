using Platform.SharedKernel;

namespace Platform.Modules.Workflow.Domain;

/// <summary>Table <c>project_services</c>: one catalog service inside a project, the unit that is assigned, tracked and rated.</summary>
public sealed class ProjectServiceItem
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public short ServiceNo { get; set; }

    public string Reference { get; set; } = string.Empty;

    public Guid CatalogServiceId { get; set; }

    /// <summary>DESIGN or IMPLEMENTATION (copied from the catalog when the service is created).</summary>
    public string ServiceType { get; set; } = ServiceTypes.Design;

    public string Status { get; set; } = ServiceStatuses.Draft;

    public string? ResumeStatus { get; set; }

    public string? AwaitingReturnStatus { get; set; }

    public DateTimeOffset StatusChangedAt { get; set; }

    public short RevisionsUsed { get; set; }

    public short RevisionsAllowed { get; set; } = 3;

    public Guid? CurrentFreelancerId { get; set; }

    public Guid? CurrentAssignmentId { get; set; }

    public bool IsHandoverOffer { get; set; }

    public Guid? LinkedDesignServiceId { get; set; }

    public string? ClientNote { get; set; }

    public DateTimeOffset? SubmittedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }
}

/// <summary>Table <c>service_status_history</c> (append-only): who changed the status, when, from and to (architecture 11.6 M-1).</summary>
public sealed class ServiceStatusHistory
{
    public Guid Id { get; set; }

    /// <summary>Database-generated order within the table.</summary>
    public long Seq { get; set; }

    public Guid ProjectServiceId { get; set; }

    public Guid ProjectId { get; set; }

    public string TransitionCode { get; set; } = string.Empty;

    /// <summary>Null means "from DRAFT" (entering DRAFT is never recorded).</summary>
    public string? FromStatus { get; set; }

    public string ToStatus { get; set; } = string.Empty;

    /// <summary>USER or SYSTEM.</summary>
    public string ActorType { get; set; } = ActorTypes.User;

    public Guid? ActorUserId { get; set; }

    /// <summary>CLIENT, FREELANCER or ADMIN (null for SYSTEM).</summary>
    public string? ActorRole { get; set; }

    public Guid? FreelancerId { get; set; }

    public Guid? AssignmentId { get; set; }

    public string? Reason { get; set; }

    public string? TriggerEvent { get; set; }

    public Guid? TriggeredByServiceId { get; set; }

    public short RevisionsUsed { get; set; }

    public string? CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }
}

public static class ServiceTypes
{
    public const string Design = "DESIGN";
    public const string Implementation = "IMPLEMENTATION";
}

/// <summary>Service statuses (SRS section 4.1). Values equal the database values.</summary>
public static class ServiceStatuses
{
    public const string Draft = "DRAFT";
    public const string WaitingForDesign = "WAITING_FOR_DESIGN";
    public const string Submitted = "SUBMITTED";
    public const string PendingAcceptance = "PENDING_ACCEPTANCE";
    public const string PendingClientApproval = "PENDING_CLIENT_APPROVAL";
    public const string InProgress = "IN_PROGRESS";
    public const string AwaitingClient = "AWAITING_CLIENT";
    public const string Delivered = "DELIVERED";
    public const string Revision = "REVISION";
    public const string OnHold = "ON_HOLD";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Draft, WaitingForDesign, Submitted, PendingAcceptance, PendingClientApproval, InProgress, AwaitingClient, Delivered, Revision, OnHold, Completed, Cancelled,
    };

    /// <summary>The client may still change the service or its design files in these statuses.</summary>
    public static bool IsBeforeAssignment(string status) => status is Draft or Submitted or WaitingForDesign;

    /// <summary>COMPLETED and CANCELLED are final (BR-15).</summary>
    public static bool IsFinal(string status) => status is Completed or Cancelled;

    /// <summary>Work has started (the freelancer accepted): the client can no longer cancel (OQ-10).</summary>
    public static bool IsWorkStarted(string status) => status is InProgress or AwaitingClient or Delivered or Revision or OnHold;

    /// <summary>Statuses an admin can put on hold (T-17); also the only values <c>resume_status</c> may hold.</summary>
    public static bool IsHoldable(string status) => status is InProgress or AwaitingClient or Delivered or Revision;
}

public static class ActorTypes
{
    public const string User = "USER";
    public const string System = "SYSTEM";
}

/// <summary>Who performs a status change. A USER has an id and a role (CLIENT, FREELANCER, ADMIN); SYSTEM names its trigger event.</summary>
public sealed record StatusActor(string Type, Guid? UserId, string? Role, string? TriggerEvent)
{
    public const string ClientRole = "CLIENT";
    public const string FreelancerRole = "FREELANCER";
    public const string AdminRole = "ADMIN";
    public const string SystemRole = "SYSTEM";

    public static StatusActor Client(Guid userId) => new(ActorTypes.User, userId, ClientRole, null);

    public static StatusActor Freelancer(Guid userId) => new(ActorTypes.User, userId, FreelancerRole, null);

    public static StatusActor Admin(Guid userId) => new(ActorTypes.User, userId, AdminRole, null);

    public static StatusActor System(string triggerEvent) => new(ActorTypes.System, null, null, triggerEvent);

    /// <summary>The role name used by the transition table (SYSTEM for system actors).</summary>
    public string TableRole => Type == ActorTypes.System ? SystemRole : Role ?? string.Empty;
}

/// <summary>
/// One row of the transition table (SRS section 4.2): code, the statuses it may start from, the status it ends in, who may do it,
/// whether a reason is mandatory (BR-14) and the 409 code returned when the service is in another status.
/// <see cref="To"/> equal to <see cref="ServiceTransitions.ResumePointer"/> means "the status stored in resume_status" (T-18).
/// </summary>
public sealed record TransitionDefinition(
    string Code,
    IReadOnlyList<string> From,
    string To,
    string Description,
    IReadOnlyList<string> Actors,
    bool ReasonRequired,
    string NotAllowedCode);

/// <summary>
/// The transition table. B2 holds T-01..T-05 and T-17..T-22. T-06..T-16 (hand-over, questions, delivery, revisions, acceptance)
/// belong to B3 and are added here, in this one place, never as ad-hoc status assignments.
/// </summary>
public static class ServiceTransitions
{
    public const string T01 = "T-01";
    public const string T02 = "T-02";
    public const string T03 = "T-03";
    public const string T04 = "T-04";
    public const string T05 = "T-05";
    public const string T06 = "T-06";
    public const string T07 = "T-07";
    public const string T08 = "T-08";
    public const string T09 = "T-09";
    public const string T10 = "T-10";
    public const string T11 = "T-11";
    public const string T12 = "T-12";
    public const string T13 = "T-13";
    public const string T14 = "T-14";
    public const string T15 = "T-15";
    public const string T16 = "T-16";
    public const string T17 = "T-17";
    public const string T18 = "T-18";
    public const string T19 = "T-19";
    public const string T20 = "T-20";
    public const string T21 = "T-21";
    public const string T22 = "T-22";

    /// <summary>Marker for "return to <c>resume_status</c>".</summary>
    public const string ResumePointer = "@resume";

    /// <summary>Marker for "return to <c>awaiting_return_status</c>" (T-12).</summary>
    public const string AwaitingPointer = "@awaiting";

    private static readonly string[] SystemActor = [StatusActor.SystemRole];

    private static readonly string[] Client = [StatusActor.ClientRole];
    private static readonly string[] Freelancer = [StatusActor.FreelancerRole];
    private static readonly string[] Admin = [StatusActor.AdminRole];

    private static readonly string[] NonFinal =
    [
        ServiceStatuses.WaitingForDesign, ServiceStatuses.Submitted, ServiceStatuses.PendingAcceptance, ServiceStatuses.PendingClientApproval,
        ServiceStatuses.InProgress, ServiceStatuses.AwaitingClient, ServiceStatuses.Delivered, ServiceStatuses.Revision, ServiceStatuses.OnHold,
    ];

    public static readonly IReadOnlyList<TransitionDefinition> All =
    [
        new(T01, [ServiceStatuses.Draft], ServiceStatuses.Submitted, "Client submits the service (no unfinished design link)", Client, false, "transition_not_allowed"),
        new(T02, [ServiceStatuses.Draft], ServiceStatuses.WaitingForDesign, "Client submits an implementation linked to a design that is not completed", Client, false, "transition_not_allowed"),
        new(T03, [ServiceStatuses.Submitted], ServiceStatuses.PendingAcceptance, "Admin assigns an eligible freelancer", Admin, false, "service_not_submitted"),
        new(T04, [ServiceStatuses.PendingAcceptance], ServiceStatuses.InProgress, "Freelancer accepts a normal assignment", Freelancer, false, "offer_not_pending"),
        new(T05, [ServiceStatuses.PendingAcceptance], ServiceStatuses.Submitted, "Freelancer declines; the service goes back to the admin", Freelancer, true, "offer_not_pending"),
        new(T06, [ServiceStatuses.WaitingForDesign], ServiceStatuses.PendingAcceptance, "Auto hand-over: the linked design is completed and its designer is an eligible implementer", SystemActor, false, "service_not_waiting_for_design"),
        new(T07, [ServiceStatuses.WaitingForDesign], ServiceStatuses.Submitted, "The linked design is completed and its designer is not eligible", SystemActor, false, "service_not_waiting_for_design"),
        new(T08, [ServiceStatuses.PendingAcceptance], ServiceStatuses.PendingClientApproval, "Freelancer accepts the hand-over offer (1st acceptance)", Freelancer, false, "offer_not_pending"),
        new(T09, [ServiceStatuses.PendingClientApproval], ServiceStatuses.InProgress, "Client approves the freelancer as implementer (2nd acceptance)", Client, false, "approval_not_pending"),
        new(T10, [ServiceStatuses.PendingClientApproval], ServiceStatuses.Submitted, "Client declines the implementer; the admin chooses", Client, true, "approval_not_pending"),
        new(T11, [ServiceStatuses.InProgress, ServiceStatuses.Revision], ServiceStatuses.AwaitingClient, "Freelancer asks the client for information", Freelancer, true, "service_not_askable"),
        new(T12, [ServiceStatuses.AwaitingClient], AwaitingPointer, "Client replies", Client, false, "service_not_awaiting_client"),
        new(T13, [ServiceStatuses.InProgress], ServiceStatuses.Delivered, "Freelancer delivers (at least one file or link)", Freelancer, false, "service_not_in_progress"),
        new(T14, [ServiceStatuses.Delivered], ServiceStatuses.Revision, "Client requests changes (while rounds are left)", Client, true, "service_not_delivered"),
        new(T15, [ServiceStatuses.Revision], ServiceStatuses.Delivered, "Freelancer re-delivers", Freelancer, false, "service_not_in_revision"),
        new(T16, [ServiceStatuses.Delivered], ServiceStatuses.Completed, "Client accepts the delivery", Client, false, "service_not_delivered"),
        new(T17, [ServiceStatuses.InProgress, ServiceStatuses.AwaitingClient, ServiceStatuses.Delivered, ServiceStatuses.Revision], ServiceStatuses.OnHold, "Admin puts the service on hold", Admin, true, "service_not_holdable"),
        new(T18, [ServiceStatuses.OnHold], ResumePointer, "Admin resumes the service", Admin, false, "service_not_on_hold"),
        new(T19, [ServiceStatuses.Submitted, ServiceStatuses.WaitingForDesign, ServiceStatuses.PendingAcceptance, ServiceStatuses.PendingClientApproval], ServiceStatuses.Cancelled, "Client cancels before work starts", Client, true, "cancel_not_allowed_after_work_started"),
        new(T20, NonFinal, ServiceStatuses.Cancelled, "Admin cancels at any time", Admin, true, "service_not_cancellable"),
        new(T21, [ServiceStatuses.PendingAcceptance, ServiceStatuses.PendingClientApproval, ServiceStatuses.InProgress, ServiceStatuses.AwaitingClient, ServiceStatuses.Delivered, ServiceStatuses.Revision, ServiceStatuses.OnHold], ServiceStatuses.PendingAcceptance, "Admin reassigns to another eligible freelancer", Admin, true, "service_not_reassignable"),
        new(T22, [ServiceStatuses.WaitingForDesign], ServiceStatuses.Submitted, "Admin unlinks the service from its design", Admin, true, "service_not_waiting_for_design"),
    ];

    public static TransitionDefinition? Find(string code) => All.FirstOrDefault(t => t.Code == code);

    /// <summary>
    /// T-01 or T-02 for a service being submitted (architecture 11.6 M-2): an implementation linked to a design that is not
    /// COMPLETED waits for it; everything else goes to the admin queue.
    /// </summary>
    public static string ForSubmission(string serviceType, Guid? linkedDesignServiceId, string? linkedDesignStatus)
        => serviceType == ServiceTypes.Implementation && linkedDesignServiceId is not null && linkedDesignStatus != ServiceStatuses.Completed
            ? T02
            : T01;
}

public static class WorkflowErrors
{
    public static readonly Error TransitionNotAllowed = new("transition_not_allowed", "This change is not allowed for the service's current status.");

    public static readonly Error ServiceFinal = new("service_final", "The service is completed or cancelled and cannot change any more (BR-15).");

    public static readonly Error ActorNotAllowed = new("forbidden", "Your role cannot do this.");

    public static readonly Error RevisionLimitReached = new("revision_limit_reached", "The revision rounds of this service are used up (BR-12). An admin can grant more.");

    public static Error UnknownTransition(string code) => new("transition_not_allowed", "Unknown transition " + code + ".");

    public static Error NotAllowed(TransitionDefinition transition, string status)
    {
        ArgumentNullException.ThrowIfNull(transition);
        if (ServiceStatuses.IsFinal(status))
        {
            return ServiceFinal;
        }

        return new Error(transition.NotAllowedCode, $"{transition.Code} cannot start from status {status}.");
    }

    public static Error ReasonInvalid(string problem) => new("validation_failed", "A reason of 10 to 1,000 characters is required.", new Dictionary<string, string[]> { ["reason"] = [problem] });
}

/// <summary>
/// The one place that changes a service's status. It checks the actor (BR-13), the reason (BR-14) and the from-status against the
/// transition table, moves the status, maintains the return pointers and the current freelancer, and returns the history row to store.
/// Entering DRAFT is not a transition and writes no row; DRAFT never appears as <c>ToStatus</c>.
/// </summary>
public static class ServiceStateMachine
{
    public const int ReasonMin = 10;
    public const int ReasonMax = 1000;

    /// <summary>
    /// Checks a transition without changing anything: unknown code, then the actor (403 <c>forbidden</c>), then the reason (400),
    /// then the from-status (409 with the transition's own code, or <c>service_final</c>).
    /// </summary>
    public static Result<TransitionDefinition> Check(ProjectServiceItem service, string transitionCode, StatusActor actor, string? reason)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(actor);
        var transition = ServiceTransitions.Find(transitionCode);
        if (transition is null)
        {
            return Result.Failure<TransitionDefinition>(WorkflowErrors.UnknownTransition(transitionCode));
        }

        if (!transition.Actors.Contains(actor.TableRole))
        {
            return Result.Failure<TransitionDefinition>(WorkflowErrors.ActorNotAllowed);
        }

        var cleanReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (transition.ReasonRequired)
        {
            if (cleanReason is null)
            {
                return Result.Failure<TransitionDefinition>(WorkflowErrors.ReasonInvalid("required"));
            }

            if (cleanReason.Length is < ReasonMin or > ReasonMax)
            {
                return Result.Failure<TransitionDefinition>(WorkflowErrors.ReasonInvalid("length_10_1000"));
            }
        }
        else if (cleanReason is { Length: > ReasonMax })
        {
            return Result.Failure<TransitionDefinition>(WorkflowErrors.ReasonInvalid("length_10_1000"));
        }

        if (!transition.From.Contains(service.Status)
            || transition.To == ServiceTransitions.ResumePointer && service.ResumeStatus is null
            || transition.To == ServiceTransitions.AwaitingPointer && service.AwaitingReturnStatus is null)
        {
            return Result.Failure<TransitionDefinition>(WorkflowErrors.NotAllowed(transition, service.Status));
        }

        if (transition.Code == ServiceTransitions.T14 && service.RevisionsUsed >= service.RevisionsAllowed)
        {
            return Result.Failure<TransitionDefinition>(WorkflowErrors.RevisionLimitReached);
        }

        return Result.Success(transition);
    }

    /// <param name="newFreelancerId">The freelancer being offered the service (T-03, T-21).</param>
    /// <param name="newAssignmentId">The new assignment row (T-03, T-21).</param>
    public static Result<ServiceStatusHistory> Apply(
        ProjectServiceItem service,
        string transitionCode,
        StatusActor actor,
        DateTimeOffset now,
        string? reason = null,
        string? correlationId = null,
        Guid? triggeredByServiceId = null,
        Guid? newFreelancerId = null,
        Guid? newAssignmentId = null)
    {
        var check = Check(service, transitionCode, actor, reason);
        if (check.IsFailure)
        {
            return Result.Failure<ServiceStatusHistory>(check.Error);
        }

        var transition = check.Value;
        var cleanReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        var to = transition.To == ServiceTransitions.ResumePointer ? service.ResumeStatus!
            : transition.To == ServiceTransitions.AwaitingPointer ? service.AwaitingReturnStatus!
            : transition.To;

        if (transition.Code is ServiceTransitions.T03 or ServiceTransitions.T21 or ServiceTransitions.T06 && (newFreelancerId is null || newAssignmentId is null))
        {
            throw new ArgumentException("T-03 and T-21 need the new freelancer and assignment.", nameof(newFreelancerId));
        }

        var from = service.Status;
        var historyFreelancerId = service.CurrentFreelancerId;
        var historyAssignmentId = service.CurrentAssignmentId;
        service.Status = to;
        service.StatusChangedAt = now;
        switch (transition.Code)
        {
            case ServiceTransitions.T01 or ServiceTransitions.T02:
                service.SubmittedAt = now;
                break;
            case ServiceTransitions.T03:
                service.CurrentFreelancerId = newFreelancerId;
                service.CurrentAssignmentId = newAssignmentId;
                service.IsHandoverOffer = false;
                historyFreelancerId = newFreelancerId;
                historyAssignmentId = newAssignmentId;
                break;
            case ServiceTransitions.T04:
                service.StartedAt ??= now;
                break;
            case ServiceTransitions.T05:
                service.CurrentFreelancerId = null;
                service.CurrentAssignmentId = null;
                service.IsHandoverOffer = false;
                break;
            case ServiceTransitions.T06:
                service.CurrentFreelancerId = newFreelancerId;
                service.CurrentAssignmentId = newAssignmentId;
                service.IsHandoverOffer = true;
                historyFreelancerId = newFreelancerId;
                historyAssignmentId = newAssignmentId;
                break;
            case ServiceTransitions.T09:
                service.StartedAt ??= now;
                service.IsHandoverOffer = false;
                break;
            case ServiceTransitions.T10:
                service.CurrentFreelancerId = null;
                service.CurrentAssignmentId = null;
                service.IsHandoverOffer = false;
                break;
            case ServiceTransitions.T11:
                service.AwaitingReturnStatus = from;
                break;
            case ServiceTransitions.T12:
                service.AwaitingReturnStatus = null;
                break;
            case ServiceTransitions.T14:
                service.RevisionsUsed++;
                break;
            case ServiceTransitions.T16:
                service.CompletedAt = now;
                break;
            case ServiceTransitions.T17:
                service.ResumeStatus = from;
                break;
            case ServiceTransitions.T18:
                service.ResumeStatus = null;
                break;
            case ServiceTransitions.T19 or ServiceTransitions.T20:
                service.ResumeStatus = null;
                service.AwaitingReturnStatus = null;
                service.CancelledAt = now;
                service.IsHandoverOffer = false;
                if (from is ServiceStatuses.PendingAcceptance or ServiceStatuses.PendingClientApproval)
                {
                    // an offer that was never accepted: the client must not learn who was offered (BR-28)
                    service.CurrentFreelancerId = null;
                    service.CurrentAssignmentId = null;
                }

                break;
            case ServiceTransitions.T21:
                service.ResumeStatus = null;
                service.AwaitingReturnStatus = null;
                service.CurrentFreelancerId = newFreelancerId;
                service.CurrentAssignmentId = newAssignmentId;
                service.IsHandoverOffer = false;
                historyFreelancerId = newFreelancerId;
                historyAssignmentId = newAssignmentId;
                break;
            case ServiceTransitions.T22:
                service.LinkedDesignServiceId = null;
                break;
        }

        return Result.Success(new ServiceStatusHistory
        {
            Id = Guid.CreateVersion7(),
            ProjectServiceId = service.Id,
            ProjectId = service.ProjectId,
            TransitionCode = transition.Code,
            FromStatus = from == ServiceStatuses.Draft ? null : from,
            ToStatus = to,
            ActorType = actor.Type,
            ActorUserId = actor.UserId,
            ActorRole = actor.Role,
            FreelancerId = historyFreelancerId,
            AssignmentId = historyAssignmentId,
            Reason = cleanReason,
            TriggerEvent = actor.TriggerEvent,
            TriggeredByServiceId = triggeredByServiceId,
            RevisionsUsed = service.RevisionsUsed,
            CorrelationId = correlationId,
            OccurredAt = now,
        });
    }
}

/// <summary>Pure rules around the workflow that need no database (unit-tested).</summary>
public static class ServiceRules
{
    /// <summary>
    /// BR-28: the offered freelancer's name is hidden from the client until the offer is accepted. Only the status decides:
    /// a never-accepted offer has no freelancer on the row after a cancel, and PENDING_ACCEPTANCE is the only offered state of B2.
    /// </summary>
    public static bool ClientMaySeeFreelancer(string status, Guid? currentFreelancerId)
        => currentFreelancerId is not null && status is not ServiceStatuses.PendingAcceptance and not ServiceStatuses.Draft;

    /// <summary>An offer older than 48 hours needs a reminder (BR-30). Offers never expire.</summary>
    public static bool ReminderDue(string status, DateTimeOffset statusChangedAt, DateTimeOffset now)
        => status == ServiceStatuses.PendingAcceptance && now - statusChangedAt >= TimeSpan.FromHours(48);

    /// <summary>The workflow actions (section 11.2 names) the viewer may use now. B2 holds assign, accept, decline, hold, resume, cancel, reassign, unlink-design.</summary>
    public static IReadOnlyList<string> AllowedActions(string viewerRole, bool isAssigned, string status, bool isHandoverOffer, string serviceType, int revisionsUsed = 0, int revisionsAllowed = 3)
    {
        var actions = new List<string>();
        switch (viewerRole)
        {
            case StatusActor.ClientRole:
                if (ServiceTransitions.Find(ServiceTransitions.T19)!.From.Contains(status))
                {
                    actions.Add("cancel");
                }

                switch (status)
                {
                    case ServiceStatuses.PendingClientApproval:
                        actions.Add("approve-handover");
                        actions.Add("decline-handover");
                        break;
                    case ServiceStatuses.AwaitingClient:
                        actions.Add("reply");
                        break;
                    case ServiceStatuses.Delivered:
                        actions.Add("accept-delivery");
                        if (revisionsUsed < revisionsAllowed)
                        {
                            actions.Add("request-revision");
                        }

                        break;
                    case ServiceStatuses.Completed:
                        actions.Add("rate");
                        break;
                }

                break;
            case StatusActor.FreelancerRole when isAssigned:
                switch (status)
                {
                    case ServiceStatuses.PendingAcceptance:
                        actions.Add("accept");   // a hand-over offer is the 1st acceptance (T-08), a normal one starts the work (T-04)
                        actions.Add("decline");
                        break;
                    case ServiceStatuses.InProgress:
                        actions.Add("ask");
                        actions.Add("deliver");
                        break;
                    case ServiceStatuses.Revision:
                        actions.Add("ask");
                        actions.Add("deliver");
                        break;
                }

                break;
            case StatusActor.AdminRole:
                if (status == ServiceStatuses.Submitted) { actions.Add("assign"); }
                if (ServiceTransitions.Find(ServiceTransitions.T17)!.From.Contains(status)) { actions.Add("hold"); }
                if (status == ServiceStatuses.OnHold) { actions.Add("resume"); }
                if (ServiceTransitions.Find(ServiceTransitions.T21)!.From.Contains(status)) { actions.Add("reassign"); }
                if (status == ServiceStatuses.WaitingForDesign) { actions.Add("unlink-design"); }
                if (ServiceTransitions.Find(ServiceTransitions.T20)!.From.Contains(status)) { actions.Add("cancel"); }
                if (ServiceStatuses.IsWorkStarted(status)) { actions.Add("grant-revisions"); }
                break;
        }

        return actions;
    }

    /// <summary>The client needs to act: B2 has no such state yet (approval of hand-overs, replies and acceptance come with B3).</summary>
    public static bool NeedsMyAction(string viewerRole, bool isAssigned, string status)
        => viewerRole == StatusActor.FreelancerRole && isAssigned && status is ServiceStatuses.PendingAcceptance or ServiceStatuses.Revision
           || viewerRole == StatusActor.AdminRole && status == ServiceStatuses.Submitted
           || viewerRole == StatusActor.ClientRole && status is ServiceStatuses.PendingClientApproval or ServiceStatuses.AwaitingClient or ServiceStatuses.Delivered;
}
