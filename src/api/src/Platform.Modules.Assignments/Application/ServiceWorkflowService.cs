using Microsoft.EntityFrameworkCore;
using Platform.Modules.Assignments.Domain;
using Platform.Modules.Files.Application;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Projects.Application;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Application;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Assignments.Application;

/// <summary>
/// Body of the service actions (architecture 11.2): <c>version</c> is the row version read from the service (optional; a stale one gives 409
/// <c>status_changed</c>), <c>reason</c> (10-1000 characters where the SRS requires it), <c>freelancerId</c> (assign, reassign) and
/// <c>linkedAction</c> (<c>cancel</c> or <c>unlink</c>) when a design with waiting implementation services is cancelled (BR-19).
/// </summary>
public sealed record ServiceActionRequest(string? Version = null, string? Reason = null, Guid? FreelancerId = null, string? LinkedAction = null);

/// <summary>A freelancer who may be offered the service (FR-38), with what the admin needs to choose.</summary>
public sealed record CandidateDto(
    Guid Id,
    string DisplayName,
    IReadOnlyList<string> WorkRoles,
    int OpenWorkload,
    int PendingOffers,
    decimal? AvgRating,
    int RatingsCount,
    bool CoversCity,
    int PastDeclines,
    bool IsCurrent);

public static class AssignmentErrors
{
    public static readonly Error NotFound = new("not_found", "The service does not exist or is not yours.");
    public static readonly Error StatusChanged = new("status_changed", "The service was changed by someone else. Reload and try again.");
    public static readonly Error SameFreelancer = new("same_freelancer", "The service is already with this freelancer.");

    public static Error NotEligible(string reason) => new("freelancer_not_eligible", "This freelancer cannot be offered the service (BR-04).", new Dictionary<string, string[]> { ["freelancerId"] = [reason] });

    public static Error Invalid(string field, string problem) => ProjectErrors.Invalid(new Dictionary<string, string[]> { [field] = [problem] });
}

/// <summary>
/// The workflow engine of B2 (SRS 4.2 T-03, T-04, T-05, T-17..T-22): every action loads the service for the caller (404 when it is not
/// theirs), asks <see cref="ServiceStateMachine"/> through <see cref="ServiceStatusChanger"/> (the only place that changes a status), keeps the assignment rows
/// and their history, derives the project status (SRS 4.4) and audits it. The status, history, assignment and project rows are saved together.
/// Nobody accepts, approves or declines on someone else's behalf (BR-25): each action is allowed to one role only.
/// </summary>
public sealed partial class ServiceWorkflowService(AppDbContext db, ServiceStatusChanger changer, ProjectsService projects, IAuditLog audit, TimeProvider clock, FileService files, IDomainEvents? events = null)
{
    private const string ServiceEntity = "PROJECT_SERVICE";

    private sealed record Loaded(ProjectServiceItem Service, Project Project);

    // ---------- admin actions ----------

    /// <summary>T-03: offer a SUBMITTED service to an eligible freelancer (admin).</summary>
    public Task<Result<ServiceSummaryDto>> AssignAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
        => OfferAsync(user, serviceId, request, ServiceTransitions.T03, ct);

    /// <summary>T-21: offer the service to another eligible freelancer; the previous one loses access at once (BR-18, admin).</summary>
    public Task<Result<ServiceSummaryDto>> ReassignAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
        => OfferAsync(user, serviceId, request, ServiceTransitions.T21, ct);

    /// <summary>T-17: pause the service (admin, reason required).</summary>
    public Task<Result<ServiceSummaryDto>> HoldAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
        => SimpleAsync(user, serviceId, request, ServiceTransitions.T17, ct);

    /// <summary>T-18: return to the status the hold came from (admin).</summary>
    public Task<Result<ServiceSummaryDto>> ResumeAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
        => SimpleAsync(user, serviceId, request, ServiceTransitions.T18, ct);

    /// <summary>T-22: unlink an implementation from its design and send it to the admin queue (admin, reason required).</summary>
    public Task<Result<ServiceSummaryDto>> UnlinkDesignAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
        => SimpleAsync(user, serviceId, request, ServiceTransitions.T22, ct);

    // ---------- freelancer actions ----------

    /// <summary>T-04: the offered freelancer accepts a normal assignment; work starts.</summary>
    public async Task<Result<ServiceSummaryDto>> AcceptAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var (service, project) = (loaded.Value.Service, loaded.Value.Project);
        var actor = ActorFor(user);
        var code = service.IsHandoverOffer ? ServiceTransitions.T08 : ServiceTransitions.T04;   // a hand-over offer is the 1st of two acceptances
        var check = ServiceStateMachine.Check(service, code, actor, null);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        var assignment = await CurrentAssignmentAsync(service, ct);
        if (assignment is null) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.StatusChanged); }

        var now = clock.GetUtcNow();
        var applied = changer.Change(service, code, actor);
        assignment.State = code == ServiceTransitions.T08 ? AssignmentStates.AwaitingClientApproval : AssignmentStates.Active;
        assignment.RespondedAt = now;
        AddAssignmentHistory(assignment, "ACCEPTED", null, user, actor, null, applied.Value.Id, now);
        if (code == ServiceTransitions.T04) { project.WorkStartedAt ??= now; }
        return await FinishAsync(user, loaded.Value, code == ServiceTransitions.T08 ? "SERVICE_HANDOVER_ACCEPTED" : "SERVICE_ACCEPTED", null, ct);
    }

    /// <summary>T-05: the offered freelancer declines (reason 10-1000 characters); the service returns to the admin queue.</summary>
    public async Task<Result<ServiceSummaryDto>> DeclineAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var service = loaded.Value.Service;
        var actor = ActorFor(user);
        var check = ServiceStateMachine.Check(service, ServiceTransitions.T05, actor, request?.Reason);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        var assignment = await CurrentAssignmentAsync(service, ct);
        if (assignment is null) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.StatusChanged); }

        var now = clock.GetUtcNow();
        var reason = request!.Reason!.Trim();
        var applied = changer.Change(service, ServiceTransitions.T05, actor, reason);
        assignment.State = AssignmentStates.Declined;
        assignment.RespondedAt = now;
        assignment.DeclineReason = reason;
        Close(assignment, "DECLINED", now);
        AddAssignmentHistory(assignment, "DECLINED", null, user, actor, reason, applied.Value.Id, now);
        return await FinishAsync(user, loaded.Value, "SERVICE_DECLINED", reason, ct);
    }

    // ---------- cancel (client before work starts, admin any time) ----------

    /// <summary>
    /// T-19 (client, before work starts) or T-20 (admin, any time). Cancelling a design that has implementation services waiting for it needs
    /// <c>linkedAction</c> (BR-19): <c>cancel</c> cancels them too, <c>unlink</c> (admin only, T-22) sends them to the admin queue.
    /// </summary>
    public async Task<Result<ServiceSummaryDto>> CancelAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var (service, project) = (loaded.Value.Service, loaded.Value.Project);
        var actor = ActorFor(user);
        var isAdmin = actor.Role == StatusActor.AdminRole;
        var code = isAdmin ? ServiceTransitions.T20 : ServiceTransitions.T19;
        var check = ServiceStateMachine.Check(service, code, actor, request?.Reason);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        var waiting = service.ServiceType == ServiceTypes.Design
            ? await db.Set<ProjectServiceItem>().Where(s => s.ProjectId == project.Id && s.LinkedDesignServiceId == service.Id && s.Status == ServiceStatuses.WaitingForDesign).ToListAsync(ct)
            : [];
        var linkedAction = request?.LinkedAction?.Trim().ToLowerInvariant();
        if (waiting.Count > 0)
        {
            if (linkedAction is null) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.Invalid("linkedAction", "required")); }
            if (linkedAction is not ("cancel" or "unlink")) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.Invalid("linkedAction", "invalid")); }
            if (linkedAction == "unlink" && !isAdmin) { return Result.Failure<ServiceSummaryDto>(AssignmentErrors.Invalid("linkedAction", "admin_only")); }
        }

        var now = clock.GetUtcNow();
        var reason = request!.Reason!.Trim();
        var openAssignment = service.CurrentAssignmentId is null ? null : await CurrentAssignmentAsync(service, ct);
        var offeredFreelancer = service.CurrentFreelancerId;
        var applied = changer.Change(service, code, actor, reason);
        await CloseInfoRequestsAsync(service.Id, ct);
        if (openAssignment is not null)
        {
            Close(openAssignment, "SERVICE_CANCELLED", now);
            openAssignment.State = AssignmentStates.Withdrawn;
            AddAssignmentHistory(openAssignment, "WITHDRAWN", offeredFreelancer, user, actor, reason, applied.Value.Id, now);
        }

        foreach (var linked in waiting)
        {
            var linkedCode = linkedAction == "unlink" ? ServiceTransitions.T22 : code;
            var linkedResult = changer.Change(linked, linkedCode, actor, reason, null, service.Id);
            if (linkedResult.IsFailure) { return Result.Failure<ServiceSummaryDto>(linkedResult.Error); }
        }

        return await FinishAsync(user, loaded.Value, isAdmin ? "SERVICE_CANCELLED_BY_ADMIN" : "SERVICE_CANCELLED_BY_CLIENT", reason, ct);
    }

    // ---------- candidates ----------

    /// <summary>Eligible freelancers for the service (BR-04) with workload, rating, city coverage and earlier declines (FR-38, admin only).</summary>
    public async Task<Result<IReadOnlyList<CandidateDto>>> CandidatesAsync(Guid serviceId, CancellationToken ct)
    {
        var service = await db.Set<ProjectServiceItem>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId && s.Status != ServiceStatuses.Draft, ct);
        if (service is null) { return Result.Failure<IReadOnlyList<CandidateDto>>(AssignmentErrors.NotFound); }

        var cityId = await db.Set<Project>().AsNoTracking().Where(p => p.Id == service.ProjectId).Select(p => p.CityId).FirstAsync(ct);
        var workRole = RequiredWorkRole(service.ServiceType);
        var catalogId = service.CatalogServiceId;
        var people = await (from u in db.Set<AppUser>().AsNoTracking()
                            where u.Status == UserStatus.Active
                                  && db.Set<RoleGrant>().Any(g => g.UserId == u.Id && g.Role == "FREELANCER" && g.RevokedAt == null)
                                  && db.Set<FreelancerWorkRole>().Any(w => w.FreelancerId == u.Id && w.WorkRole == workRole)
                                  && db.Set<FreelancerServiceLink>().Any(l => l.FreelancerId == u.Id && l.CatalogServiceId == catalogId)
                            orderby u.FullName
                            select new { u.Id, u.FullName }).ToListAsync(ct);
        var ids = people.Select(p => p.Id).ToList();
        var roles = await db.Set<FreelancerWorkRole>().AsNoTracking().Where(w => ids.Contains(w.FreelancerId)).ToListAsync(ct);
        var overview = await db.Set<FreelancerOverview>().AsNoTracking().Where(o => ids.Contains(o.FreelancerId)).ToDictionaryAsync(o => o.FreelancerId, ct);
        var inCity = cityId is null
            ? ids.ToHashSet()
            : (await db.Set<FreelancerCityLink>().AsNoTracking().Where(c => ids.Contains(c.FreelancerId) && c.CityId == cityId).Select(c => c.FreelancerId).ToListAsync(ct)).ToHashSet();
        var declines = await db.Set<ServiceAssignment>().AsNoTracking()
            .Where(a => a.ProjectServiceId == serviceId && a.State == AssignmentStates.Declined && ids.Contains(a.FreelancerId))
            .GroupBy(a => a.FreelancerId).Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Id, g => g.Count, ct);
        IReadOnlyList<CandidateDto> list = people.Select(p =>
        {
            overview.TryGetValue(p.Id, out var o);
            return new CandidateDto(
                p.Id, p.FullName, roles.Where(r => r.FreelancerId == p.Id).Select(r => r.WorkRole).Order().ToList(),
                o?.OpenWorkload ?? 0, o?.PendingOffers ?? 0, o?.AvgRating, o?.RatingsCount ?? 0,
                inCity.Contains(p.Id), declines.GetValueOrDefault(p.Id), service.CurrentFreelancerId == p.Id);
        }).ToList();
        return Result.Success(list);
    }

    // ---------- shared steps ----------

    /// <summary>The work role a freelancer must hold for a service type (BR-04).</summary>
    public static string RequiredWorkRole(string serviceType) => serviceType == ServiceTypes.Design ? "DESIGNER" : "IMPLEMENTER";

    private async Task<Result<ServiceSummaryDto>> OfferAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, string code, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var service = loaded.Value.Service;
        var actor = ActorFor(user);
        var check = ServiceStateMachine.Check(service, code, actor, request?.Reason);
        if (check.IsFailure) { return Result.Failure<ServiceSummaryDto>(check.Error); }

        if (request?.FreelancerId is not { } freelancerId || freelancerId == Guid.Empty)
        {
            return Result.Failure<ServiceSummaryDto>(AssignmentErrors.Invalid("freelancerId", "required"));
        }

        if (code == ServiceTransitions.T21 && freelancerId == service.CurrentFreelancerId)
        {
            return Result.Failure<ServiceSummaryDto>(AssignmentErrors.SameFreelancer);
        }

        if (await EligibilityProblemAsync(freelancerId, service, ct) is { } problem)
        {
            return Result.Failure<ServiceSummaryDto>(AssignmentErrors.NotEligible(problem));
        }

        var now = clock.GetUtcNow();
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        var previousFreelancer = service.CurrentFreelancerId;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        ServiceAssignment? old = null;
        if (code == ServiceTransitions.T21 && service.CurrentAssignmentId is not null)
        {
            old = await CurrentAssignmentAsync(service, ct);
            if (old is not null)
            {
                old.State = AssignmentStates.Withdrawn;
                Close(old, "REASSIGNED", now);
                if (await SaveAsync(ct) is { } saveFailure)   // frees the "one open assignment per service" slot before the new offer is inserted
                {
                    return Result.Failure<ServiceSummaryDto>(saveFailure);
                }
            }
        }

        var assignment = new ServiceAssignment
        {
            Id = Guid.CreateVersion7(),
            ProjectServiceId = service.Id,
            ProjectId = service.ProjectId,
            FreelancerId = freelancerId,
            AssignmentType = code == ServiceTransitions.T03 ? AssignmentTypes.AdminAssignment : AssignmentTypes.Reassignment,
            PreviousFreelancerId = previousFreelancer,
            OfferedBy = user.Id,
            OfferedAt = now,
            State = AssignmentStates.Offered,
        };
        db.Set<ServiceAssignment>().Add(assignment);
        var applied = changer.Change(service, code, actor, reason, null, null, freelancerId, assignment.Id);
        if (code == ServiceTransitions.T21) { await CloseInfoRequestsAsync(service.Id, ct); }
        if (old is not null)
        {
            AddAssignmentHistory(old, "WITHDRAWN", previousFreelancer, user, actor, reason, applied.Value.Id, now);
        }

        AddAssignmentHistory(assignment, "OFFERED", previousFreelancer, user, actor, reason, applied.Value.Id, now);
        var result = await FinishAsync(user, loaded.Value, code == ServiceTransitions.T03 ? "SERVICE_ASSIGNED" : "SERVICE_REASSIGNED", reason, ct);
        if (result.IsSuccess) { await tx.CommitAsync(ct); }
        return result;
    }

    private async Task<Result<ServiceSummaryDto>> SimpleAsync(CurrentUser user, Guid serviceId, ServiceActionRequest? request, string code, CancellationToken ct)
    {
        var loaded = await LoadAsync(user, serviceId, request?.Version, ct);
        if (loaded.IsFailure) { return Result.Failure<ServiceSummaryDto>(loaded.Error); }
        var actor = ActorFor(user);
        var change = changer.Change(loaded.Value.Service, code, actor, request?.Reason);
        if (change.IsFailure) { return Result.Failure<ServiceSummaryDto>(change.Error); }

        var audited = code switch { ServiceTransitions.T17 => "SERVICE_HELD", ServiceTransitions.T18 => "SERVICE_RESUMED", _ => "SERVICE_UNLINKED_FROM_DESIGN" };
        return await FinishAsync(user, loaded.Value, audited, change.Value.Reason, ct);
    }

    /// <summary>Derives the project status, writes the audit row, saves everything together and returns the caller's view of the service.</summary>
    private async Task<Result<ServiceSummaryDto>> FinishAsync(CurrentUser user, Loaded loaded, string auditAction, string? reason, CancellationToken ct)
    {
        var (service, project) = (loaded.Service, loaded.Project);
        var now = clock.GetUtcNow();
        var statuses = (await db.Set<ProjectServiceItem>().Where(s => s.ProjectId == project.Id).ToListAsync(ct)).Select(s => s.Status).ToList();   // tracked rows keep their new status
        var derived = ProjectRules.DeriveStatus(project.Status, statuses);
        if (derived != project.Status)
        {
            var before = project.Status;
            project.Status = derived;
            project.UpdatedAt = now;
            project.ClosedAt = derived is ProjectStatuses.Completed or ProjectStatuses.Cancelled ? now : null;
            audit.Record(user, new AuditEntry("PROJECT_STATUS_CHANGED", "PROJECT", project.Id, new { status = before }, new { status = derived }, ProjectId: project.Id));
        }

        audit.Record(user, new AuditEntry(auditAction, ServiceEntity, service.Id, After: new { service.Reference, service.Status }, Reason: reason, ProjectId: project.Id));
        if (await SaveAsync(ct) is { } failure)
        {
            return Result.Failure<ServiceSummaryDto>(failure);
        }

        // after a decline the freelancer no longer holds the service (BR-18), so the answer is built from the neutral admin view (it names nobody)
        var viewer = service.Status == ServiceStatuses.Submitted && user.IsInRole(Roles.Freelancer) ? new CurrentUser(user.Id, [Roles.Admin]) : user;
        return await projects.GetServiceAsync(viewer, service.Id, ct);
    }

    private async Task<Error?> SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return AssignmentErrors.StatusChanged;
        }
        catch (DbUpdateException ex) when (IsConcurrencyConflict(ex))
        {
            // two parallel calls on the same service: the loser hits the "one open assignment" unique index (or a serialization failure)
            return AssignmentErrors.StatusChanged;
        }
    }

    /// <summary>
    /// True for a unique violation, serialization failure or deadlock raised by PostgreSQL, or a guard trigger (SQLSTATE 42501, e.g.
    /// "a delivered round is frozen") firing because a parallel call already changed the row: a lost race, not a bug (B3-BUG-03).
    /// The code checks the status first, so a guard that still fires means the state changed in between.
    /// </summary>
    public static bool IsConcurrencyConflict(DbUpdateException ex)
        => ex.InnerException is Npgsql.PostgresException
        {
            SqlState: Npgsql.PostgresErrorCodes.UniqueViolation or Npgsql.PostgresErrorCodes.SerializationFailure or Npgsql.PostgresErrorCodes.DeadlockDetected
                or Npgsql.PostgresErrorCodes.InsufficientPrivilege,
        };

    /// <summary>Loads the service and its project for the caller. A service the caller may not see is 404; a stale <c>version</c> is 409 <c>status_changed</c>.</summary>
    private async Task<Result<Loaded>> LoadAsync(CurrentUser user, Guid serviceId, string? version, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var service = await db.Set<ProjectServiceItem>().FirstOrDefaultAsync(s => s.Id == serviceId, ct);
        if (service is null || service.Status == ServiceStatuses.Draft)
        {
            return Result.Failure<Loaded>(AssignmentErrors.NotFound);
        }

        var project = await db.Set<Project>().FirstAsync(p => p.Id == service.ProjectId, ct);
        var allowed = ServiceViewer.From(user).Role switch
        {
            StatusActor.AdminRole => true,
            StatusActor.FreelancerRole => service.CurrentFreelancerId == user.Id,
            _ => project.ClientId == user.Id,
        };
        if (!allowed)
        {
            return Result.Failure<Loaded>(AssignmentErrors.NotFound);
        }

        if (!string.IsNullOrWhiteSpace(version)
            && version.Trim() != db.Entry(service).Property<uint>("xmin").CurrentValue.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            return Result.Failure<Loaded>(AssignmentErrors.StatusChanged);
        }

        return Result.Success(new Loaded(service, project));
    }

    private static StatusActor ActorFor(CurrentUser user) => ServiceViewer.From(user).Role switch
    {
        StatusActor.AdminRole => StatusActor.Admin(user.Id),
        StatusActor.FreelancerRole => StatusActor.Freelancer(user.Id),
        _ => StatusActor.Client(user.Id),
    };

    private Task<ServiceAssignment?> CurrentAssignmentAsync(ProjectServiceItem service, CancellationToken ct)
        => db.Set<ServiceAssignment>().FirstOrDefaultAsync(a => a.Id == service.CurrentAssignmentId, ct);

    private static void Close(ServiceAssignment assignment, string endReason, DateTimeOffset now)
    {
        assignment.EndedAt = now;
        assignment.EndReason = endReason;
    }

    private void AddAssignmentHistory(ServiceAssignment a, string eventType, Guid? fromFreelancerId, CurrentUser user, StatusActor actor, string? reason, Guid statusHistoryId, DateTimeOffset now)
        => db.Set<AssignmentHistory>().Add(new AssignmentHistory
        {
            Id = Guid.CreateVersion7(),
            AssignmentId = a.Id,
            ProjectServiceId = a.ProjectServiceId,
            ProjectId = a.ProjectId,
            EventType = eventType,
            AssignmentType = a.AssignmentType,
            FromFreelancerId = fromFreelancerId,
            ToFreelancerId = a.FreelancerId,
            ActorType = actor.Type,
            ActorUserId = user.Id,
            ActorRole = actor.Role,
            Reason = reason,
            StatusHistoryId = statusHistoryId,
            OccurredAt = now,
        });

    /// <summary>BR-04: active freelancer, holds the matching work role, enabled for the catalog service. Null means eligible. A city outside the coverage is only a warning (candidates list).</summary>
    private async Task<string?> EligibilityProblemAsync(Guid freelancerId, ProjectServiceItem service, CancellationToken ct)
    {
        var user = await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == freelancerId, ct);
        if (user is null || !await db.Set<RoleGrant>().AnyAsync(g => g.UserId == freelancerId && g.Role == "FREELANCER" && g.RevokedAt == null, ct))
        {
            return "not_found";
        }

        if (user.Status != UserStatus.Active) { return "inactive"; }
        var role = RequiredWorkRole(service.ServiceType);
        if (!await db.Set<FreelancerWorkRole>().AnyAsync(w => w.FreelancerId == freelancerId && w.WorkRole == role, ct)) { return "role_mismatch"; }
        if (!await db.Set<FreelancerServiceLink>().AnyAsync(l => l.FreelancerId == freelancerId && l.CatalogServiceId == service.CatalogServiceId, ct)) { return "service_not_enabled"; }
        return null;
    }
}
