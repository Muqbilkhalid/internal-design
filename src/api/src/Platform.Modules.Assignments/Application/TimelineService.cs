using Microsoft.EntityFrameworkCore;
using Platform.Modules.Assignments.Domain;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Projects.Application;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Assignments.Application;

/// <summary>
/// One entry of a timeline. <c>Kind</c> is STATUS (a status change) or ASSIGNMENT (an offer, acceptance, decline or withdrawal; admins and the
/// freelancer concerned only). Names are shown to admins; the freelancer is shown to a client only after they accepted (BR-28).
/// </summary>
public sealed record TimelineEventDto(
    Guid Id,
    string Kind,
    DateTimeOffset OccurredAt,
    Guid ServiceId,
    string ServiceReference,
    string? TransitionCode,
    string? EventType,
    string? FromStatus,
    string? ToStatus,
    string ActorType,
    string? ActorRole,
    string? ActorName,
    string? Reason,
    Guid? FreelancerId,
    string? FreelancerName,
    string? AssignmentType,
    string? TriggerEvent);

/// <summary>Project and service history, filtered by the caller's role (SRS AUD-05). Newest first unless <c>asc</c>.</summary>
public sealed class TimelineService(AppDbContext db, ProjectsService projects)
{
    public const int MaxEvents = 500;

    public async Task<Result<IReadOnlyList<TimelineEventDto>>> ServiceAsync(CurrentUser user, Guid serviceId, bool ascending, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var visible = await projects.GetServiceAsync(user, serviceId, ct);
        if (visible.IsFailure)
        {
            return Result.Failure<IReadOnlyList<TimelineEventDto>>(visible.Error);
        }

        return Result.Success(await BuildAsync(user, [serviceId], ascending, ct));
    }

    public async Task<Result<IReadOnlyList<TimelineEventDto>>> ProjectAsync(CurrentUser user, Guid projectId, bool ascending, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var ids = await projects.VisibleServiceIdsAsync(user, projectId, ct);
        if (ids.Count == 0 && await projects.ProjectVisibleAsync(user, projectId, ct))
        {
            return Result.Success<IReadOnlyList<TimelineEventDto>>([]); // a DRAFT writes no history (P5M5-3)
        }

        return ids.Count == 0
            ? Result.Failure<IReadOnlyList<TimelineEventDto>>(ProjectErrors.NotFound)
            : Result.Success(await BuildAsync(user, ids, ascending, ct));
    }

    private async Task<IReadOnlyList<TimelineEventDto>> BuildAsync(CurrentUser user, IReadOnlyList<Guid> serviceIds, bool ascending, CancellationToken ct)
    {
        var role = ServiceViewer.From(user).Role;
        var me = user.Id;
        var statusRows = await db.Set<ServiceStatusHistory>().AsNoTracking().Where(h => serviceIds.Contains(h.ProjectServiceId)).OrderBy(h => h.Seq).ToListAsync(ct);
        var assignmentRows = role == StatusActor.ClientRole
            ? []
            : await db.Set<AssignmentHistory>().AsNoTracking().Where(h => serviceIds.Contains(h.ProjectServiceId)).OrderBy(h => h.Seq).ToListAsync(ct);
        var references = await db.Set<ProjectServiceItem>().AsNoTracking().Where(s => serviceIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Reference, ct);

        var userIds = new HashSet<Guid>();
        if (role == StatusActor.AdminRole)
        {
            foreach (var r in statusRows) { AddIfAny(userIds, r.ActorUserId); AddIfAny(userIds, r.FreelancerId); }
            foreach (var r in assignmentRows) { AddIfAny(userIds, r.ActorUserId); AddIfAny(userIds, r.ToFreelancerId); }
        }
        else
        {
            foreach (var r in statusRows.Where(r => role != StatusActor.FreelancerRole || r.FreelancerId == me)) { AddIfAny(userIds, r.FreelancerId); }
        }

        var ids = userIds.ToList();
        var names = ids.Count == 0 ? [] : await db.Set<AppUser>().AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        string? Name(Guid? id) => id is { } v ? names.GetValueOrDefault(v) : null;

        var events = new List<(long Seq, int Order, TimelineEventDto Dto)>();
        foreach (var h in statusRows)
        {
            Guid? freelancer = h.FreelancerId;
            string? reason = h.Reason;
            switch (role)
            {
                case StatusActor.ClientRole:
                    if (!TimelineRules.ClientSeesStatusRow(h.TransitionCode)) { continue; }
                    if (!TimelineRules.ClientSeesRowFreelancer(h.TransitionCode, h.FromStatus, h.FreelancerId)) { freelancer = null; }
                    if (!TimelineRules.ClientSeesReason(h.TransitionCode)) { reason = null; }
                    break;
                case StatusActor.FreelancerRole:
                    if (!TimelineRules.FreelancerSeesRowFreelancer(h.FreelancerId, me)) { freelancer = null; }
                    if (!TimelineRules.FreelancerSeesReason(h.TransitionCode, h.FreelancerId, me)) { reason = null; }
                    break;
            }

            events.Add((h.Seq, 0, new TimelineEventDto(
                h.Id, "STATUS", h.OccurredAt, h.ProjectServiceId, references.GetValueOrDefault(h.ProjectServiceId, string.Empty), h.TransitionCode, null,
                h.FromStatus, h.ToStatus, h.ActorType, h.ActorRole, role == StatusActor.AdminRole ? Name(h.ActorUserId) : null, reason,
                freelancer, Name(freelancer), null, h.TriggerEvent)));
        }

        foreach (var h in assignmentRows)
        {
            if (role == StatusActor.FreelancerRole && !TimelineRules.FreelancerSeesAssignmentEvent(h.FromFreelancerId, h.ToFreelancerId, me)) { continue; }
            // UAT-10: the admin's reassign reason (T-21) goes to the freelancer who gets the service only; the replaced one (the WITHDRAWN row names them as "to") never sees it
            var isReassign = h.StatusHistoryId is { } sid && statusRows.Any(r => r.Id == sid && r.TransitionCode == ServiceTransitions.T21);
            var assignmentReason = role == StatusActor.FreelancerRole && isReassign && !(h.EventType == "OFFERED" && TimelineRules.FreelancerSeesAssignmentReason(h.ToFreelancerId, me)) ? null : h.Reason;
            events.Add((h.Seq, 1, new TimelineEventDto(
                h.Id, "ASSIGNMENT", h.OccurredAt, h.ProjectServiceId, references.GetValueOrDefault(h.ProjectServiceId, string.Empty), null, h.EventType,
                null, null, h.ActorType, h.ActorRole, role == StatusActor.AdminRole ? Name(h.ActorUserId) : null, assignmentReason,
                h.ToFreelancerId, Name(h.ToFreelancerId), h.AssignmentType, h.TriggerEvent)));
        }

        var ordered = ascending
            ? events.OrderBy(e => e.Dto.OccurredAt).ThenBy(e => e.Order).ThenBy(e => e.Seq)
            : events.OrderByDescending(e => e.Dto.OccurredAt).ThenByDescending(e => e.Order).ThenByDescending(e => e.Seq);
        return ordered.Take(MaxEvents).Select(e => e.Dto).ToList();
    }

    private static void AddIfAny(HashSet<Guid> set, Guid? id)
    {
        if (id is { } v)
        {
            set.Add(v);
        }
    }
}
