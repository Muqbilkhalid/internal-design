using Microsoft.EntityFrameworkCore;
using Platform.Modules.Assignments.Domain;
using Platform.Modules.Files.Domain;
using Platform.Modules.Projects.Application;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.SharedKernel;

namespace Platform.Modules.Assignments.Application;

/// <summary>
/// B3 part of the workflow engine (SRS 4.2 T-06..T-16): questions and replies, deliverables and deliveries, revisions, acceptance of the
/// delivery, the automatic hand-over to the same freelancer and its double acceptance. Every status change still goes through
/// <see cref="ServiceStatusChanger"/> and writes its history row; nobody acts for someone else (BR-25).
/// </summary>
public sealed partial class ServiceWorkflowService
{
    private const int QuestionMax = 1000;
    private const int ReplyMax = 5000;
    private const int NoteMax = 2000;
    private const int MaxReplyAttachments = 5;

    // ---------- ask / reply (T-11, T-12) ----------

    /// <summary>T-11: the freelancer asks the client for information; the service waits in AWAITING_CLIENT.</summary>
    public async Task<Result<ServiceSummaryDto>> AskAsync(CurrentUser user, Guid serviceId, AskRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var service = loaded.Value.Service;
        var actor = ActorFor(user);
        var question = request?.Question?.Trim();
        var check = ServiceStateMachine.Check(service, ServiceTransitions.T11, actor, question);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        var now = clock.GetUtcNow();
        changer.Change(service, ServiceTransitions.T11, actor, question);
        db.Set<ServiceInfoRequest>().Add(new ServiceInfoRequest { Id = Guid.CreateVersion7(), ProjectServiceId = service.Id, AskedBy = user.Id, Question = question!, AskedAt = now, Status = "OPEN" });
        return await FinishAsync(user, loaded.Value, "SERVICE_QUESTION_ASKED", null, ct);
    }

    /// <summary>T-12: the client answers; the service returns to the status it came from.</summary>
    public async Task<Result<ServiceSummaryDto>> ReplyAsync(CurrentUser user, Guid serviceId, ReplyRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var service = loaded.Value.Service;
        var actor = ActorFor(user);
        var check = ServiceStateMachine.Check(service, ServiceTransitions.T12, actor, null);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        var text = request?.Text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > ReplyMax)
        {
            return Result.Failure<ServiceSummaryDto>(AssignmentErrors.Invalid("text", string.IsNullOrEmpty(text) ? "required" : "length_1_5000"));
        }

        var open = await db.Set<ServiceInfoRequest>().FirstOrDefaultAsync(r => r.ProjectServiceId == service.Id && r.Status == "OPEN", ct);
        if (open is null) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.StatusChanged); }

        // P6M1-3: attachments on the reply. Each file is the client's own, scanned clean, purpose INFO_REPLY, not used before.
        var fileIds = (request?.FileIds ?? []).Where(f => f != Guid.Empty).Distinct().ToList();
        if (fileIds.Count > MaxReplyAttachments)
        {
            return Result.Failure<ServiceSummaryDto>(AssignmentErrors.Invalid("fileIds", "max_5"));
        }

        var now = clock.GetUtcNow();
        foreach (var fileId in fileIds)
        {
            var file = await files.FindAttachableAsync(user.Id, fileId, FilePurposes.InfoReply, ct);
            if (file is null) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.Invalid("fileIds", "file_not_available")); }
            file.ProjectId = service.ProjectId;
            file.AttachedAt = now;
            db.Set<InfoRequestAttachment>().Add(new InfoRequestAttachment { InfoRequestId = open.Id, FileId = file.Id });
        }

        open.Status = "ANSWERED";
        open.Answer = text;
        open.AnsweredBy = user.Id;
        open.AnsweredAt = clock.GetUtcNow();
        changer.Change(service, ServiceTransitions.T12, actor);
        return await FinishAsync(user, loaded.Value, "SERVICE_QUESTION_ANSWERED", null, ct);
    }

    /// <summary>Questions of a service, oldest first (the client, the assigned freelancer and admins).</summary>
    public async Task<Result<IReadOnlyList<InfoRequestDto>>> InfoRequestsAsync(CurrentUser user, Guid serviceId, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, null, ct);
        // UAT-07: a reassigned freelancer who delivered a round reads, read-only, only the questions they asked themselves (BR-27).
        Guid? onlyAskedBy = null;
        if (loaded.IsFailure)
        {
            var isFreelancer = ServiceViewer.From(user).Role == StatusActor.FreelancerRole;
            var service = isFreelancer ? await db.Set<ProjectServiceItem>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId, ct) : null;
            if (service is null || service.Status == ServiceStatuses.Draft
                || !await db.Set<DeliveryRound>().AnyAsync(r => r.ProjectServiceId == serviceId && r.FreelancerId == user.Id && r.Status != DeliveryRoundStatuses.Draft, ct))
            {
                return Result.Failure<IReadOnlyList<InfoRequestDto>>(loaded.Error);
            }

            onlyAskedBy = user.Id;
        }

        var rows = await db.Set<ServiceInfoRequest>().AsNoTracking().Where(r => r.ProjectServiceId == serviceId && (onlyAskedBy == null || r.AskedBy == onlyAskedBy)).OrderBy(r => r.AskedAt).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var attached = await (from a in db.Set<InfoRequestAttachment>().AsNoTracking()
                              join f in db.Set<FileRecord>() on a.FileId equals f.Id
                              where ids.Contains(a.InfoRequestId)
                              orderby f.CreatedAt
                              select new { a.InfoRequestId, Dto = new InfoAttachmentDto(f.Id, f.OriginalName, f.ContentType, f.SizeBytes) }).ToListAsync(ct);
        var byRequest = attached.GroupBy(x => x.InfoRequestId).ToDictionary(g => g.Key, g => (IReadOnlyList<InfoAttachmentDto>)g.Select(x => x.Dto).ToList());
        IReadOnlyList<InfoRequestDto> list = rows.Select(r => new InfoRequestDto(
            r.Id, r.Question, r.AskedAt, r.Status, r.Answer, r.AnsweredAt, byRequest.GetValueOrDefault(r.Id) ?? [])).ToList();
        return Result.Success(list);
    }

    private async Task CloseInfoRequestsAsync(Guid serviceId, CancellationToken ct)
    {
        foreach (var open in await db.Set<ServiceInfoRequest>().Where(r => r.ProjectServiceId == serviceId && r.Status == "OPEN").ToListAsync(ct))
        {
            open.Status = "CLOSED";
        }
    }

    // ---------- deliverables (files and links, grouped by round) ----------

    /// <summary>Adds a file or a link to the freelancer's draft round (created on the first item). Only while IN_PROGRESS or REVISION.</summary>
    public async Task<Result<DeliveryRoundDto>> AddDeliverableAsync(CurrentUser user, Guid serviceId, AddDeliverableRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, null, ct);
        if (loaded.IsFailure) { return Result.Failure<DeliveryRoundDto>(loaded.Error); }
        var service = loaded.Value.Service;
        if (ServiceViewer.From(user).Role != StatusActor.FreelancerRole) { return Result.Failure<DeliveryRoundDto>(WorkflowErrors.ActorNotAllowed); }
        if (service.Status is not (ServiceStatuses.InProgress or ServiceStatuses.Revision))
        {
            return Result.Failure<DeliveryRoundDto>(ServiceStatuses.IsFinal(service.Status) ? WorkflowErrors.ServiceFinal : DeliveryErrors.NotDeliverable);
        }

        var hasFile = request?.FileId is { } f && f != Guid.Empty;
        var url = request?.Url?.Trim();
        var hasUrl = !string.IsNullOrEmpty(url);
        if (hasFile == hasUrl)
        {
            return Result.Failure<DeliveryRoundDto>(AssignmentErrors.Invalid(hasFile ? "url" : "fileId", "exactly_one_of_fileId_url"));
        }

        if (hasUrl && (url!.Length > 2048 || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
        {
            return Result.Failure<DeliveryRoundDto>(AssignmentErrors.Invalid("url", "https_url_up_to_2048"));
        }

        var note = CleanText(request!.Note);
        if (note is { Length: > 1000 }) { return Result.Failure<DeliveryRoundDto>(AssignmentErrors.Invalid("note", "max_1000")); }
        if (CleanText(request.Title) is { Length: > 200 }) { return Result.Failure<DeliveryRoundDto>(AssignmentErrors.Invalid("title", "max_200")); }

        var now = clock.GetUtcNow();
        FileRecord? file = null;
        if (hasFile)
        {
            file = await files.FindAttachableAsync(user.Id, request.FileId!.Value, FilePurposes.Deliverable, ct);
            if (file is null) { return Result.Failure<DeliveryRoundDto>(AssignmentErrors.Invalid("fileId", "file_not_available")); }
            file.ProjectId = service.ProjectId;
            file.AttachedAt = now;
        }

        var round = await DraftRoundAsync(service, user.Id, create: true, ct);
        var count = await db.Set<Deliverable>().CountAsync(d => d.DeliveryRoundId == round!.Id, ct);
        db.Set<Deliverable>().Add(new Deliverable
        {
            Id = Guid.CreateVersion7(),
            DeliveryRoundId = round!.Id,
            ProjectServiceId = service.Id,
            Kind = file is null ? "LINK" : "FILE",
            FileId = file?.Id,
            Url = file is null ? url : null,
            Title = CleanText(request.Title) ?? file?.OriginalName ?? url!.Replace("https://", string.Empty, StringComparison.Ordinal)[..Math.Min(200, url.Length - 8)],
            Note = note,
            SortOrder = (short)count,
        });
        if (await SaveAsync(ct) is { } failure) { return Result.Failure<DeliveryRoundDto>(failure); }
        return Result.Success((await RoundDtosAsync(service.Id, round.Id, ct)).Single());
    }

    /// <summary>Removes an item from the draft round. A delivered round is frozen (409 <c>deliverable_frozen</c>).</summary>
    public async Task<Result> RemoveDeliverableAsync(CurrentUser user, Guid serviceId, Guid deliverableId, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, null, ct);
        if (loaded.IsFailure) { return Result.Failure(loaded.Error); }
        if (ServiceViewer.From(user).Role != StatusActor.FreelancerRole) { return Result.Failure(WorkflowErrors.ActorNotAllowed); }
        var item = await db.Set<Deliverable>().FirstOrDefaultAsync(d => d.Id == deliverableId && d.ProjectServiceId == serviceId, ct);
        var round = item is null ? null : await db.Set<DeliveryRound>().FirstAsync(r => r.Id == item.DeliveryRoundId, ct);
        if (item is null || round is null || round.FreelancerId != user.Id) { return Result.Failure(DeliveryErrors.NotFound); }
        if (round.Status != DeliveryRoundStatuses.Draft) { return Result.Failure(DeliveryErrors.DeliverableFrozen); }

        db.Set<Deliverable>().Remove(item);
        if (item.FileId is { } fileId && await db.Set<FileRecord>().FirstOrDefaultAsync(x => x.Id == fileId, ct) is { } file)
        {
            file.AttachedAt = null;   // the file can be attached again or is purged as an orphan
        }

        return await SaveAsync(ct) is { } failure ? Result.Failure(failure) : Result.Success();
    }

    /// <summary>
    /// The rounds of a service with their files and links. The client sees delivered rounds only; the assigned freelancer also sees their own draft;
    /// a freelancer who was reassigned keeps read-only access to the rounds they prepared (DA-02); admins see all.
    /// </summary>
    public async Task<Result<IReadOnlyList<DeliveryRoundDto>>> DeliveriesAsync(CurrentUser user, Guid serviceId, CancellationToken ct)
    {
        var role = ServiceViewer.From(user).Role;
        var service = await db.Set<ProjectServiceItem>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId, ct);
        if (service is null || service.Status == ServiceStatuses.Draft) { return Result.Failure<IReadOnlyList<DeliveryRoundDto>>(DeliveryErrors.NotFound); }

        IReadOnlyList<DeliveryRoundDto> rounds;
        if (role == StatusActor.FreelancerRole && service.CurrentFreelancerId != user.Id)
        {
            rounds = (await RoundDtosAsync(serviceId, null, ct, onlyFreelancerId: user.Id)).Where(r => r.Status != DeliveryRoundStatuses.Draft).ToList();
            return rounds.Count == 0 ? Result.Failure<IReadOnlyList<DeliveryRoundDto>>(DeliveryErrors.NotFound) : Result.Success(rounds);
        }

        var visible = await db.Set<Platform.Modules.Projects.Domain.Project>().AsNoTracking()
            .AnyAsync(p => p.Id == service.ProjectId && (role != StatusActor.ClientRole || p.ClientId == user.Id), ct);
        if (!visible) { return Result.Failure<IReadOnlyList<DeliveryRoundDto>>(DeliveryErrors.NotFound); }

        var all = await RoundDtosAsync(serviceId, null, ct);
        rounds = role == StatusActor.ClientRole ? all.Where(r => r.Status != DeliveryRoundStatuses.Draft).ToList() : all;
        return Result.Success(rounds);
    }

    // ---------- deliver, revise, accept (T-13..T-16) ----------

    /// <summary>T-13 (from IN_PROGRESS) or T-15 (from REVISION): delivers the draft round; at least one file or link is needed (BR-16).</summary>
    public async Task<Result<ServiceSummaryDto>> DeliverAsync(CurrentUser user, Guid serviceId, DeliverRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var service = loaded.Value.Service;
        var actor = ActorFor(user);
        var code = service.Status == ServiceStatuses.Revision ? ServiceTransitions.T15 : ServiceTransitions.T13;
        var check = ServiceStateMachine.Check(service, code, actor, null);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        var note = CleanText(request?.Note);
        if (note is { Length: > NoteMax }) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.Invalid("note", "max_2000")); }

        var round = await DraftRoundAsync(service, user.Id, create: false, ct);
        if (round is null || !await db.Set<Deliverable>().AnyAsync(d => d.DeliveryRoundId == round.Id, ct))
        {
            return Result.Failure<ServiceSummaryDto>(DeliveryErrors.NoDeliverables);
        }

        var now = clock.GetUtcNow();
        round.Status = DeliveryRoundStatuses.Delivered;
        round.DeliveryNote = note;
        round.DeliveredAt = now;
        round.DeliveredBy = user.Id;
        round.FreelancerId = user.Id;
        changer.Change(service, code, actor);
        return await FinishAsync(user, loaded.Value, "SERVICE_DELIVERED", null, ct);
    }

    /// <summary>T-14: the client asks for changes (reason 10-1000 characters) while rounds are left (BR-12); 409 <c>revision_limit_reached</c> otherwise.</summary>
    public async Task<Result<ServiceSummaryDto>> RequestRevisionAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var service = loaded.Value.Service;
        var actor = ActorFor(user);
        var check = ServiceStateMachine.Check(service, ServiceTransitions.T14, actor, request?.Reason);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        var round = await LatestRoundAsync(service.Id, DeliveryRoundStatuses.Delivered, ct);
        if (round is null) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.StatusChanged); }

        var reason = request!.Reason!.Trim();
        changer.Change(service, ServiceTransitions.T14, actor, reason);
        round.Status = DeliveryRoundStatuses.RevisionRequested;
        round.ReviewedAt = clock.GetUtcNow();
        round.ReviewedBy = user.Id;
        round.RevisionComment = reason;
        round.RevisionNo = service.RevisionsUsed;
        return await FinishAsync(user, loaded.Value, "SERVICE_REVISION_REQUESTED", reason, ct);
    }

    /// <summary>
    /// T-16: the client accepts the delivery; the service is COMPLETED (design: the final design; implementation: the site hand-over). A completed design
    /// then releases the implementation services that wait for it: T-06 offers each to the same freelancer when they hold the Implementer role and
    /// are eligible, otherwise T-07 sends it to the admin queue. No admin can accept for the client.
    /// </summary>
    public async Task<Result<ServiceSummaryDto>> AcceptDeliveryAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var service = loaded.Value.Service;
        var actor = ActorFor(user);
        var check = ServiceStateMachine.Check(service, ServiceTransitions.T16, actor, null);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        var round = await LatestRoundAsync(service.Id, DeliveryRoundStatuses.Delivered, ct);
        if (round is null) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.StatusChanged); }

        var now = clock.GetUtcNow();
        var designerId = service.CurrentFreelancerId;
        var assignment = service.CurrentAssignmentId is null ? null : await CurrentAssignmentAsync(service, ct);
        var applied = changer.Change(service, ServiceTransitions.T16, actor);
        round.Status = DeliveryRoundStatuses.Accepted;
        round.ReviewedAt = now;
        round.ReviewedBy = user.Id;
        if (assignment is not null)
        {
            assignment.State = AssignmentStates.Completed;
            Close(assignment, "SERVICE_COMPLETED", now);
            AddAssignmentHistory(assignment, "COMPLETED", null, user, actor, null, applied.Value.Id, now);
        }

        if (service.ServiceType == ServiceTypes.Design)
        {
            var waiting = await db.Set<ProjectServiceItem>().Where(s => s.LinkedDesignServiceId == service.Id && s.Status == ServiceStatuses.WaitingForDesign).ToListAsync(ct);
            foreach (var next in waiting)
            {
                var system = StatusActor.System("DESIGN_COMPLETED");
                var eligible = designerId is { } id && await EligibilityProblemAsync(id, next, ct) is null;
                if (!eligible)
                {
                    changer.Change(next, ServiceTransitions.T07, system, null, null, service.Id);
                    continue;
                }

                var offer = new ServiceAssignment
                {
                    Id = Guid.CreateVersion7(),
                    ProjectServiceId = next.Id,
                    ProjectId = next.ProjectId,
                    FreelancerId = designerId!.Value,
                    AssignmentType = AssignmentTypes.HandoverOffer,
                    OfferedBy = null,
                    OfferedAt = now,
                    State = AssignmentStates.Offered,
                };
                db.Set<ServiceAssignment>().Add(offer);
                var offered = changer.Change(next, ServiceTransitions.T06, system, null, null, service.Id, designerId, offer.Id);
                db.Set<AssignmentHistory>().Add(new AssignmentHistory
                {
                    Id = Guid.CreateVersion7(),
                    AssignmentId = offer.Id,
                    ProjectServiceId = next.Id,
                    ProjectId = next.ProjectId,
                    EventType = "OFFERED",
                    AssignmentType = offer.AssignmentType,
                    ToFreelancerId = offer.FreelancerId,
                    ActorType = ActorTypes.System,
                    StatusHistoryId = offered.Value.Id,
                    OccurredAt = now,
                });
            }
        }

        return await FinishAsync(user, loaded.Value, "SERVICE_DELIVERY_ACCEPTED", null, ct);
    }

    // ---------- hand-over, second acceptance (T-09, T-10) ----------

    /// <summary>T-09: the client approves the freelancer who accepted the hand-over; the implementation starts.</summary>
    public async Task<Result<ServiceSummaryDto>> ApproveHandoverAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var (service, project) = (loaded.Value.Service, loaded.Value.Project);
        var actor = ActorFor(user);
        var check = ServiceStateMachine.Check(service, ServiceTransitions.T09, actor, null);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        var assignment = await CurrentAssignmentAsync(service, ct);
        if (assignment is null || assignment.State != AssignmentStates.AwaitingClientApproval) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.StatusChanged); }

        var now = clock.GetUtcNow();
        var applied = changer.Change(service, ServiceTransitions.T09, actor);
        assignment.State = AssignmentStates.Active;
        assignment.ClientRespondedAt = now;
        AddAssignmentHistory(assignment, "CLIENT_APPROVED", null, user, actor, null, applied.Value.Id, now);
        project.WorkStartedAt ??= now;
        return await FinishAsync(user, loaded.Value, "SERVICE_HANDOVER_APPROVED", null, ct);
    }

    /// <summary>T-10: the client declines the freelancer (reason 10-1000 characters); the service returns to the admin queue.</summary>
    public async Task<Result<ServiceSummaryDto>> DeclineHandoverAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var service = loaded.Value.Service;
        var actor = ActorFor(user);
        var check = ServiceStateMachine.Check(service, ServiceTransitions.T10, actor, request?.Reason);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        var assignment = await CurrentAssignmentAsync(service, ct);
        if (assignment is null || assignment.State != AssignmentStates.AwaitingClientApproval) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.StatusChanged); }

        var now = clock.GetUtcNow();
        var reason = request!.Reason!.Trim();
        var applied = changer.Change(service, ServiceTransitions.T10, actor, reason);
        assignment.State = AssignmentStates.ClientDeclined;
        assignment.ClientRespondedAt = now;
        assignment.ClientDeclineReason = reason;
        Close(assignment, "CLIENT_DECLINED", now);
        AddAssignmentHistory(assignment, "CLIENT_DECLINED", null, user, actor, reason, applied.Value.Id, now);
        return await FinishAsync(user, loaded.Value, "SERVICE_HANDOVER_DECLINED", reason, ct);
    }

    /// <summary>Approves several hand-overs of the client at once; each service is checked and saved on its own, so one failure does not stop the others.</summary>
    public async Task<Result<BatchApproveResultDto>> ApproveHandoversAsync(CurrentUser user, BatchApproveRequest? request, CancellationToken ct)
    {
        var ids = request?.ServiceIds?.Where(i => i != Guid.Empty).Distinct().ToList() ?? [];
        if (ids.Count is < 1 or > 50)
        {
            return Result.Failure<BatchApproveResultDto>(AssignmentErrors.Invalid("serviceIds", "count_1_50"));
        }

        var items = new List<BatchApproveItemDto>();
        foreach (var id in ids)
        {
            var result = await ApproveHandoverAsync(user, id, null, ct);
            if (result.IsFailure) { db.ChangeTracker.Clear(); }
            items.Add(new BatchApproveItemDto(id, result.IsSuccess, result.IsSuccess ? result.Value.Status : null, result.IsSuccess ? null : result.Error.Code));
        }

        var approved = items.Count(i => i.Approved);
        return Result.Success(new BatchApproveResultDto(items, approved, items.Count - approved));
    }

    // ---------- extra revision rounds (admin, audited) ----------

    /// <summary>An admin grants 1-5 extra revision rounds after the work started (reason 10-1000 characters, written to the audit log).</summary>
    public async Task<Result<ServiceSummaryDto>> GrantRevisionsAsync(CurrentUser user, Guid serviceId, GrantRevisionsRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var service = loaded.Value.Service;
        if (ServiceViewer.From(user).Role != StatusActor.AdminRole) { return Result.Failure<ServiceSummaryDto>(WorkflowErrors.ActorNotAllowed); }

        var reason = request?.Reason?.Trim();
        var errors = new Dictionary<string, string[]>();
        if (request?.Count is null or < 1 or > 5) { errors["count"] = ["range_1_5"]; }
        if (string.IsNullOrEmpty(reason)) { errors["reason"] = ["required"]; }
        else if (reason.Length is < ServiceStateMachine.ReasonMin or > ServiceStateMachine.ReasonMax) { errors["reason"] = ["length_10_1000"]; }
        if (errors.Count > 0) { return Result.Failure<ServiceSummaryDto>(ProjectErrors.Invalid(errors)); }

        if (ServiceStatuses.IsFinal(service.Status)) { return Result.Failure<ServiceSummaryDto>(WorkflowErrors.ServiceFinal); }
        if (!ServiceStatuses.IsWorkStarted(service.Status)) { return Result.Failure<ServiceSummaryDto>(DeliveryErrors.NotStarted); }

        var before = service.RevisionsAllowed;
        service.RevisionsAllowed = (short)(before + request!.Count!.Value);
        // the grant is not a status change: no history row, the audit log holds it (AUD-07)
        audit.Record(user, new AuditEntry("EXTRA_REVISIONS_GRANTED", ServiceEntity, service.Id,
            new { revisionsAllowed = before }, new { revisionsAllowed = service.RevisionsAllowed, service.Reference }, reason, service.ProjectId));
        events?.Raise("N-14", "PROJECT_SERVICE", service.Id, new Dictionary<string, string?>   // N-14: client and freelancer are told
        {
            ["projectId"] = service.ProjectId.ToString(),
            ["serviceId"] = service.Id.ToString(),
            ["actorUserId"] = user.Id.ToString(),
            ["actorRole"] = StatusActor.AdminRole,
            ["freelancerAfter"] = service.CurrentFreelancerId?.ToString(),
        });
        if (await SaveAsync(ct) is { } failure) { return Result.Failure<ServiceSummaryDto>(failure); }
        return await projects.GetServiceAsync(user, service.Id, ct);
    }

    // ---------- helpers ----------

    private async Task<DeliveryRound?> DraftRoundAsync(ProjectServiceItem service, Guid freelancerId, bool create, CancellationToken ct)
    {
        var draft = await db.Set<DeliveryRound>().FirstOrDefaultAsync(r => r.ProjectServiceId == service.Id && r.Status == DeliveryRoundStatuses.Draft, ct);
        if (draft is not null)
        {
            draft.FreelancerId = freelancerId;   // after a reassignment the new freelancer takes over the unfinished draft
            return draft;
        }

        if (!create) { return null; }
        var next = (short)((await db.Set<DeliveryRound>().Where(r => r.ProjectServiceId == service.Id).MaxAsync(r => (short?)r.RoundNo, ct) ?? 0) + 1);
        draft = new DeliveryRound { Id = Guid.CreateVersion7(), ProjectServiceId = service.Id, RoundNo = next, Status = DeliveryRoundStatuses.Draft, FreelancerId = freelancerId };
        db.Set<DeliveryRound>().Add(draft);
        return draft;
    }

    private Task<DeliveryRound?> LatestRoundAsync(Guid serviceId, string status, CancellationToken ct)
        => db.Set<DeliveryRound>().Where(r => r.ProjectServiceId == serviceId && r.Status == status).OrderByDescending(r => r.RoundNo).FirstOrDefaultAsync(ct);

    private async Task<List<DeliveryRoundDto>> RoundDtosAsync(Guid serviceId, Guid? onlyRoundId, CancellationToken ct, Guid? onlyFreelancerId = null)
    {
        var rounds = await db.Set<DeliveryRound>().AsNoTracking()
            .Where(r => r.ProjectServiceId == serviceId && (onlyRoundId == null || r.Id == onlyRoundId) && (onlyFreelancerId == null || r.FreelancerId == onlyFreelancerId))
            .OrderByDescending(r => r.RoundNo).ToListAsync(ct);
        var ids = rounds.Select(r => r.Id).ToList();
        var items = await (from d in db.Set<Deliverable>().AsNoTracking()
                           where ids.Contains(d.DeliveryRoundId)
                           join f in db.Set<FileRecord>().AsNoTracking() on d.FileId equals f.Id into fj
                           from f in fj.DefaultIfEmpty()
                           orderby d.SortOrder
                           select new { d, FileName = f != null ? f.OriginalName : null }).ToListAsync(ct);
        return rounds.Select(r => new DeliveryRoundDto(
            r.Id, r.RoundNo, r.Status, r.FreelancerId, r.DeliveryNote, r.DeliveredAt, r.ReviewedAt, r.RevisionComment, r.RevisionNo,
            items.Where(i => i.d.DeliveryRoundId == r.Id)
                .Select(i => new DeliverableDto(i.d.Id, i.d.Kind, i.d.FileId, i.FileName, i.d.Url, i.d.Title, i.d.Note, i.d.SortOrder)).ToList())).ToList();
    }

    private static string? CleanText(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
