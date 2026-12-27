using Microsoft.EntityFrameworkCore;
using Npgsql;
using Platform.Modules.Catalog.Domain;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Files.Application;
using Platform.Modules.Files.Domain;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Application;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Projects.Application;

/// <summary>
/// The client's side of projects (B2 M1 t1): create / edit / delete a draft, services, references, submit (T-01 / T-02),
/// list and get. Ownership is enforced here: a project of another client is reported as 404. Every status change goes through
/// <see cref="ServiceStatusChanger"/>; every change and its audit / history rows share one <c>SaveChanges</c>.
/// </summary>
public sealed class ProjectsService(AppDbContext db, ServiceStatusChanger changer, FileService files, IAuditLog audit, TimeProvider clock, IDomainEvents? events = null, IProjectChatInfoProvider? chatInfo = null)
{
    public const int MaxPageSize = 100;
    public const int MaxReferences = 50;
    private const string ProjectEntity = "PROJECT";
    private const string ServiceEntity = "PROJECT_SERVICE";

    // ---------- queries ----------

    /// <summary>The caller's projects, newest activity first (overload: <c>status</c> and <c>q</c> only).</summary>
    public Task<Result<PagedResult<ProjectSummaryDto>>> ListAsync(CurrentUser user, string? status, string? q, int page, int pageSize, CancellationToken ct)
        => ListAsync(user, new ProjectListQuery(Status: status, Q: q, Page: page, PageSize: pageSize), ct);

    /// <summary>
    /// <c>GET /projects</c> (FR-65, G2): a client's own projects, a freelancer's projects that hold a service of theirs, every submitted project for an admin.
    /// Project filters (<c>status</c>, <c>past</c>, <c>cityId</c>, dates, <c>q</c>) and service filters (<c>serviceStatus</c>, <c>type</c>,
    /// <c>catalogServiceId</c>, <c>freelancerId</c>: the project must hold one service meeting all of them). The chat fields come from one batch query.
    /// </summary>
    public async Task<Result<PagedResult<ProjectSummaryDto>>> ListAsync(CurrentUser user, ProjectListQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(query);
        var errors = new Dictionary<string, string[]>();
        var statusValue = query.Status?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(statusValue) && !ProjectStatuses.All.Contains(statusValue))
        {
            errors["status"] = ["invalid"];
        }

        var serviceStatuses = (query.ServiceStatus ?? []).SelectMany(x => x.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(x => x.ToUpperInvariant()).ToList();
        var isAdmin = user.IsInRole(Roles.Admin);
        var isFreelancer = !isAdmin && user.IsInRole(Roles.Freelancer);
        if (serviceStatuses.Any(x => !ServiceStatuses.All.Contains(x) || x == ServiceStatuses.Draft && (isAdmin || isFreelancer)))
        {
            errors["serviceStatus"] = ["invalid"];
        }

        var type = query.Type?.Trim().ToUpperInvariant();
        if (type is not null and not (ServiceTypes.Design or ServiceTypes.Implementation))
        {
            errors["type"] = ["invalid"];
        }

        if (query.FreelancerId is not null && !isAdmin)
        {
            errors["freelancerId"] = ["admin_only"];
        }

        var sort = query.Sort?.Trim() ?? "-updatedAt";
        if (sort is not ("-updatedAt" or "-createdAt" or "-lastMessageAt"))
        {
            errors["sort"] = ["invalid"];
        }

        if (query.CreatedFrom > query.CreatedTo) { errors["createdTo"] = ["before_from"]; }
        if (query.UpdatedFrom > query.UpdatedTo) { errors["updatedTo"] = ["before_from"]; }
        if (query.Page < 1) { errors["page"] = ["min_1"]; }
        if (query.PageSize is < 1 or > MaxPageSize) { errors["pageSize"] = ["range_1_100"]; }
        if (errors.Count > 0)
        {
            return Result.Failure<PagedResult<ProjectSummaryDto>>(ProjectErrors.Invalid(errors));
        }

        var userId = user.Id;
        var filtered = ScopeProjects(user);
        if (!string.IsNullOrEmpty(statusValue)) { filtered = filtered.Where(p => p.Status == statusValue); }
        if (query.Past is { } past)
        {
            filtered = past
                ? filtered.Where(p => p.Status == ProjectStatuses.Completed || p.Status == ProjectStatuses.Cancelled)
                : filtered.Where(p => p.Status != ProjectStatuses.Completed && p.Status != ProjectStatuses.Cancelled);
        }

        if (query.CityId is { } cityId) { filtered = filtered.Where(p => p.CityId == cityId); }
        if (query.CreatedFrom is { } cf) { filtered = filtered.Where(p => p.CreatedAt >= cf); }
        if (query.CreatedTo is { } ctTo) { filtered = filtered.Where(p => p.CreatedAt <= ctTo); }
        if (query.UpdatedFrom is { } uf) { filtered = filtered.Where(p => p.UpdatedAt >= uf); }
        if (query.UpdatedTo is { } ut) { filtered = filtered.Where(p => p.UpdatedAt <= ut); }

        if (serviceStatuses.Count > 0 || type is not null || query.CatalogServiceId is not null || query.FreelancerId is not null)
        {
            var includeDraft = !isAdmin && !isFreelancer;
            var services = db.Set<ProjectServiceItem>().AsNoTracking().Where(s => (includeDraft || s.Status != ServiceStatuses.Draft) && (!isFreelancer || s.CurrentFreelancerId == userId));
            if (serviceStatuses.Count > 0) { services = services.Where(s => serviceStatuses.Contains(s.Status)); }
            if (type is not null) { services = services.Where(s => s.ServiceType == type); }
            if (query.CatalogServiceId is { } catalogId) { services = services.Where(s => s.CatalogServiceId == catalogId); }
            if (query.FreelancerId is { } fid) { services = services.Where(s => s.CurrentFreelancerId == fid); }
            filtered = filtered.Where(p => services.Any(s => s.ProjectId == p.Id));
        }

        if (query.HasUnread is { } hasUnread)
        {
            var unreadIds = chatInfo is null ? [] : (await chatInfo.UnreadProjectIdsAsync(user, ct)).ToList();
            filtered = hasUnread ? filtered.Where(p => unreadIds.Contains(p.Id)) : filtered.Where(p => !unreadIds.Contains(p.Id));
        }

        var term = query.Q?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = "%" + EscapeLike(term) + "%";
            var normalized = "%" + EscapeLike(SearchText.Normalize(term)) + "%";
            filtered = filtered.Where(p => EF.Functions.ILike(p.Reference, pattern) || EF.Functions.ILike(EF.Property<string>(p, "title_search"), normalized));
        }

        // P7M3-4: admin list filtered only by service type / status: count the distinct projects from the services index
        // (a non-DRAFT service implies a non-DRAFT project), instead of scanning all projects (1.8 s at 40k services)
        var onlyServiceFilters = isAdmin && string.IsNullOrEmpty(statusValue) && query.Past is null && query.CityId is null
            && query.CreatedFrom is null && query.CreatedTo is null && query.UpdatedFrom is null && query.UpdatedTo is null
            && query.CatalogServiceId is null && query.FreelancerId is null && query.HasUnread is null && string.IsNullOrEmpty(term)
            && (serviceStatuses.Count > 0 || type is not null);
        int total;
        if (onlyServiceFilters)
        {
            var counted = db.Set<ProjectServiceItem>().AsNoTracking().Where(s => s.Status != ServiceStatuses.Draft);
            if (serviceStatuses.Count > 0) { counted = counted.Where(s => serviceStatuses.Contains(s.Status)); }
            if (type is not null) { counted = counted.Where(s => s.ServiceType == type); }
            total = await counted.Select(s => s.ProjectId).Distinct().CountAsync(ct);
        }
        else
        {
            total = await filtered.CountAsync(ct);
        }

        var ordered = sort switch
        {
            "-createdAt" => filtered.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id),
            "-lastMessageAt" => filtered
                .OrderBy(p => db.Set<ProjectChatActivity>().Where(a => a.ProjectId == p.Id).Select(a => a.LastMessageAt).FirstOrDefault() == null)
                .ThenByDescending(p => db.Set<ProjectChatActivity>().Where(a => a.ProjectId == p.Id).Select(a => a.LastMessageAt).FirstOrDefault())
                .ThenBy(p => p.Id),
            _ => filtered.OrderByDescending(p => p.UpdatedAt).ThenBy(p => p.Id),
        };
        var rows = await ordered
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(p => new
            {
                Project = p,
                City = db.Set<City>().Where(c => c.Id == p.CityId).Select(c => new { c.NameAr, c.NameEn }).FirstOrDefault(),
                ServiceCount = db.Set<ProjectServiceItem>().Count(s => s.ProjectId == p.Id),
            })
            .ToListAsync(ct);
        var chats = chatInfo is null || rows.Count == 0
            ? new Dictionary<Guid, ProjectChatInfo>()
            : (await chatInfo.GetAsync(user, rows.Select(r => r.Project.Id).ToList(), ct)).ToDictionary(x => x.Key, x => x.Value);
        var items = rows.Select(r =>
        {
            chats.TryGetValue(r.Project.Id, out var chat);
            return new ProjectSummaryDto(
                r.Project.Id, r.Project.Reference, r.Project.Title, r.Project.Status, r.Project.CityId, r.City?.NameAr, r.City?.NameEn,
                r.ServiceCount, r.Project.SubmittedAt, r.Project.CreatedAt, r.Project.UpdatedAt,
                chat?.Unread ?? 0, chat?.LastMessageAt, chat?.Preview);
        }).ToList();
        return Result.Success(new PagedResult<ProjectSummaryDto>(items, query.Page, query.PageSize, total));
    }

    public async Task<Result<ProjectDetailDto>> GetAsync(CurrentUser user, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var project = await ScopeProjects(user).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (project is null && IsFreelancerOnly(user) && (await FormerServiceIdsAsync(user.Id, id, ct)).Count > 0)
        {
            project = await db.Set<Project>().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);   // UAT-07: read-only, own services only
        }

        return project is null ? Result.Failure<ProjectDetailDto>(ProjectErrors.NotFound) : Result.Success(await BuildDetailAsync(project, ct, ServiceViewer.From(user)));
    }

    /// <summary>The ids of the project's services the caller may see (client and admin: every submitted one; freelancer: theirs). Empty when the project is not visible.</summary>
    /// <summary>True when the project is in the caller's scope (a client's own draft included).</summary>
    public async Task<bool> ProjectVisibleAsync(CurrentUser user, Guid projectId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        return await ScopeProjects(user).AnyAsync(p => p.Id == projectId, ct)
            || IsFreelancerOnly(user) && (await FormerServiceIdsAsync(user.Id, projectId, ct)).Count > 0;
    }

    private static bool IsFreelancerOnly(CurrentUser user) => !user.IsInRole(Roles.Admin) && user.IsInRole(Roles.Freelancer);

    /// <summary>
    /// UAT-07 (decision 2026-12-22): services of the project on which the freelancer prepared a delivered (non-draft) round but is no longer assigned.
    /// The rounds table belongs to Assignments, so it is read with parameterized SQL (as the ratings are).
    /// </summary>
    private async Task<List<Guid>> FormerServiceIdsAsync(Guid userId, Guid projectId, CancellationToken ct)
        => await db.Database.SqlQuery<Guid>($"""
            select distinct r.project_service_id as "Value" from app.delivery_rounds r join app.project_services s on s.id = r.project_service_id
            where s.project_id = {projectId} and r.freelancer_id = {userId} and r.status <> 'DRAFT' and s.status <> 'DRAFT'
            """).ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> VisibleServiceIdsAsync(CurrentUser user, Guid projectId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var userId = user.Id;
        var onlyMine = IsFreelancerOnly(user);
        var former = onlyMine ? await FormerServiceIdsAsync(userId, projectId, ct) : [];
        if (!await ScopeProjects(user).AnyAsync(p => p.Id == projectId, ct) && former.Count == 0)
        {
            return [];
        }

        return await db.Set<ProjectServiceItem>().AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.Status != ServiceStatuses.Draft && (!onlyMine || s.CurrentFreelancerId == userId || former.Contains(s.Id)))
            .Select(s => s.Id).ToListAsync(ct);
    }

    /// <summary>
    /// What the caller may see (architecture 11.1): a client their own projects; a freelancer the projects where a service is currently
    /// offered or assigned to them; an admin every submitted project (a DRAFT is only for its client). Anything else is 404.
    /// </summary>
    private IQueryable<Project> ScopeProjects(CurrentUser user)
    {
        var userId = user.Id;
        var all = db.Set<Project>().AsNoTracking();
        if (user.IsInRole(Roles.Admin))
        {
            return all.Where(p => p.Status != ProjectStatuses.Draft);
        }

        if (user.IsInRole(Roles.Freelancer))
        {
            return all.Where(p => db.Set<ProjectServiceItem>().Any(s => s.ProjectId == p.Id && s.CurrentFreelancerId == userId));
        }

        return all.Where(p => p.ClientId == userId);
    }

    // ---------- project ----------

    public async Task<Result<ProjectDetailDto>> CreateAsync(CurrentUser user, ProjectRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var now = clock.GetUtcNow();
        var errors = ProjectValidator.Validate(request, ProjectValidator.TodayInKsa(now), requireSubmitFields: false);
        if (errors.Count == 0)
        {
            await CheckLookupsAsync(request!, null, errors, ct);
        }

        if (errors.Count > 0)
        {
            return Result.Failure<ProjectDetailDto>(ProjectErrors.Invalid(errors));
        }

        var counterKey = ProjectRules.CounterKey(now);
        var project = new Project
        {
            Id = Guid.CreateVersion7(),
            Reference = ProjectRules.ProjectReferenceOf(counterKey, await NextCounterAsync(counterKey, ct)),
            ClientId = user.Id,
            Status = ProjectStatuses.Draft,
            CreatedAt = now,
            UpdatedAt = now,
        };
        Apply(project, request!);
        db.Set<Project>().Add(project);
        ReplaceChildren(project, request!, [], []);
        audit.Record(user, new AuditEntry("PROJECT_CREATED", ProjectEntity, project.Id, After: Snapshot(project)));   // no project_id while a draft: the draft can be deleted
        var failure = await SaveAsync(ct);
        return failure is not null ? Result.Failure<ProjectDetailDto>(failure) : Result.Success(await BuildDetailAsync(project, ct));
    }

    public async Task<Result<ProjectDetailDto>> UpdateAsync(CurrentUser user, Guid id, ProjectRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var project = await LoadOwnedAsync(user, id, ct);
        if (project is null)
        {
            return Result.Failure<ProjectDetailDto>(ProjectErrors.NotFound);
        }

        if (ProjectRules.CheckEditable(project.Status, project.WorkStartedAt) is { } locked)
        {
            return Result.Failure<ProjectDetailDto>(locked);
        }

        var now = clock.GetUtcNow();
        var errors = ProjectValidator.Validate(request, ProjectValidator.TodayInKsa(now), requireSubmitFields: project.Status != ProjectStatuses.Draft);
        if (errors.Count == 0)
        {
            await CheckLookupsAsync(request!, project, errors, ct);
        }

        if (errors.Count > 0)
        {
            return Result.Failure<ProjectDetailDto>(ProjectErrors.Invalid(errors));
        }

        var before = Snapshot(project);
        var spaces = await db.Set<ProjectSpace>().Where(s => s.ProjectId == id).ToListAsync(ct);
        var styles = await db.Set<ProjectStyle>().Where(s => s.ProjectId == id).ToListAsync(ct);
        Apply(project, request!);
        project.UpdatedAt = now;
        ReplaceChildren(project, request!, spaces, styles);
        audit.Record(user, new AuditEntry("PROJECT_UPDATED", ProjectEntity, project.Id, before, Snapshot(project), ProjectId: AuditProjectId(project)));
        var failure = await SaveAsync(ct);
        return failure is not null ? Result.Failure<ProjectDetailDto>(failure) : Result.Success(await BuildDetailAsync(project, ct));
    }

    /// <summary>Deletes a draft (FR-24). Its files are marked for removal; no service history exists for a draft.</summary>
    public async Task<Result> DeleteAsync(CurrentUser user, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var project = await LoadOwnedAsync(user, id, ct);
        if (project is null)
        {
            return Result.Failure(ProjectErrors.NotFound);
        }

        if (project.Status != ProjectStatuses.Draft)
        {
            return Result.Failure(ProjectErrors.NotDraft);
        }

        var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Set<ProjectServiceItem>().Where(s => s.ProjectId == id).ExecuteUpdateAsync(u => u.SetProperty(s => s.LinkedDesignServiceId, (Guid?)null), ct);
        var references = await db.Set<ProjectReference>().Where(r => r.ProjectId == id).ToListAsync(ct);
        var fileIds = references.Where(r => r.FileId != null).Select(r => r.FileId!.Value).ToList();
        foreach (var file in await db.Set<FileRecord>().Where(f => fileIds.Contains(f.Id)).ToListAsync(ct))
        {
            file.DeleteRequestedAt = now;
        }

        db.Set<ProjectReference>().RemoveRange(references);
        db.Set<ProjectSpace>().RemoveRange(await db.Set<ProjectSpace>().Where(s => s.ProjectId == id).ToListAsync(ct));
        db.Set<ProjectStyle>().RemoveRange(await db.Set<ProjectStyle>().Where(s => s.ProjectId == id).ToListAsync(ct));
        db.Set<ProjectServiceItem>().RemoveRange(await db.Set<ProjectServiceItem>().Where(s => s.ProjectId == id).ToListAsync(ct));
        db.Set<Project>().Remove(project);
        audit.Record(user, new AuditEntry("PROJECT_DELETED", ProjectEntity, project.Id, Before: Snapshot(project)));
        var failure = await SaveAsync(ct);
        if (failure is not null)
        {
            return Result.Failure(failure);
        }

        await tx.CommitAsync(ct);
        return Result.Success();
    }

    /// <summary>
    /// Submits a draft: the project becomes ACTIVE and every service goes through T-01 (SUBMITTED) or T-02 (WAITING_FOR_DESIGN,
    /// an implementation linked to a design that is not completed). 400 <c>validation_failed</c> lists what is missing (FR-23, FR-30).
    /// </summary>
    public async Task<Result<ProjectDetailDto>> SubmitAsync(CurrentUser user, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var project = await LoadOwnedAsync(user, id, ct);
        if (project is null)
        {
            return Result.Failure<ProjectDetailDto>(ProjectErrors.NotFound);
        }

        if (project.Status != ProjectStatuses.Draft)
        {
            return Result.Failure<ProjectDetailDto>(ProjectErrors.NotDraft);
        }

        var now = clock.GetUtcNow();
        var services = await db.Set<ProjectServiceItem>().Where(s => s.ProjectId == id).OrderBy(s => s.ServiceNo).ToListAsync(ct);
        var catalog = await CatalogByIdAsync(services.Select(s => s.CatalogServiceId), ct);
        var ownDesign = (await db.Set<ProjectReference>().Where(r => r.ProjectId == id && r.Purpose == ReferencePurposes.ClientDesign)
            .Select(r => r.ProjectServiceId).ToListAsync(ct)).Where(x => x != null).Select(x => x!.Value).ToHashSet();

        var errors = SubmitProblems(project, services, catalog, ownDesign, ProjectValidator.TodayInKsa(now));
        if (errors.Count > 0)
        {
            return Result.Failure<ProjectDetailDto>(ProjectErrors.Invalid(errors));
        }

        var before = Snapshot(project);
        var statusBefore = services.ToDictionary(s => s.Id, s => s.Status);
        foreach (var service in services)
        {
            var linkedStatus = service.LinkedDesignServiceId is { } link && statusBefore.TryGetValue(link, out var st) ? st : null;
            var code = ServiceTransitions.ForSubmission(service.ServiceType, service.LinkedDesignServiceId, linkedStatus);
            var result = changer.Change(service, code, StatusActor.Client(user.Id));
            if (result.IsFailure)
            {
                return Result.Failure<ProjectDetailDto>(result.Error);
            }
        }

        project.Status = ProjectStatuses.Active;
        project.SubmittedAt = now;
        project.UpdatedAt = now;
        audit.Record(user, new AuditEntry("PROJECT_SUBMITTED", ProjectEntity, project.Id, before, Snapshot(project), ProjectId: project.Id));
        events?.Raise("N-01", "PROJECT", project.Id, new Dictionary<string, string?>   // N-01: admins are told (SRS §7)
        {
            ["projectId"] = project.Id.ToString(),
            ["actorUserId"] = user.Id.ToString(),
            ["actorRole"] = StatusActor.ClientRole,
        });
        var failure = await SaveAsync(ct);
        return failure is not null ? Result.Failure<ProjectDetailDto>(failure) : Result.Success(await BuildDetailAsync(project, ct));
    }

    // ---------- services ----------

    /// <summary>
    /// Adds a service (FR-29, FR-27). On a draft project it is stored as DRAFT (no history row); on an ACTIVE project it is
    /// submitted at once, T-01 or T-02, in the same transaction (architecture 11.6 M-2).
    /// </summary>
    public async Task<Result<ServiceSummaryDto>> AddServiceAsync(CurrentUser user, Guid projectId, AddServiceRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var project = await LoadOwnedAsync(user, projectId, ct);
        if (project is null)
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.NotFound);
        }

        if (ProjectRules.CheckCanAddService(project.Status) is { } closed)
        {
            return Result.Failure<ServiceSummaryDto>(closed);
        }

        var errors = new Dictionary<string, string[]>();
        if (request is null || request.CatalogServiceId == Guid.Empty)
        {
            errors["catalogServiceId"] = ["required"];
        }

        var note = ProjectValidator.Clean(request?.Note);
        if (note is { Length: > 2000 })
        {
            errors["note"] = ["max_2000"];
        }

        var fileIds = request?.AttachedDesignFileIds?.Distinct().ToList() ?? [];
        if (request?.LinkedDesignServiceId is not null && fileIds.Count > 0)
        {
            errors["linkedDesignServiceId"] = ["link_or_own_design"];
        }

        if (errors.Count > 0)
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.Invalid(errors));
        }

        var catalogItem = await db.Set<CatalogServiceItem>().AsNoTracking().FirstOrDefaultAsync(c => c.Id == request!.CatalogServiceId && c.IsActive, ct);
        if (catalogItem is null)
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.CatalogServiceInvalid);
        }

        if (await db.Set<ProjectServiceItem>().AnyAsync(s => s.ProjectId == projectId && s.CatalogServiceId == catalogItem.Id && s.Status != ServiceStatuses.Cancelled, ct))
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.ServiceAlreadyRequested);
        }

        var isImplementation = catalogItem.ServiceType == ServiceTypes.Implementation;
        if (!isImplementation && (request!.LinkedDesignServiceId is not null || fileIds.Count > 0))
        {
            errors[request.LinkedDesignServiceId is not null ? "linkedDesignServiceId" : "attachedDesignFileIds"] = ["only_for_implementation"];
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.Invalid(errors));
        }

        ProjectServiceItem? linked = null;
        if (request!.LinkedDesignServiceId is { } linkId)
        {
            linked = await FindLinkableDesignAsync(projectId, linkId, ct);
            if (linked is null)
            {
                return Result.Failure<ServiceSummaryDto>(ProjectErrors.DesignLinkInvalid);
            }
        }

        var designFiles = new List<FileRecord>();
        foreach (var fileId in fileIds)
        {
            var file = await files.FindAttachableAsync(user.Id, fileId, FilePurposes.ClientDesign, ct);
            if (file is null)
            {
                return Result.Failure<ServiceSummaryDto>(ProjectErrors.Invalid(new Dictionary<string, string[]> { ["attachedDesignFileIds"] = ["file_not_available"] }));
            }

            designFiles.Add(file);
        }

        var isActive = project.Status == ProjectStatuses.Active;
        if (isActive && ProjectRules.DesignInputMissing(catalogItem.ServiceType, catalogItem.DesignRequirement, linked is not null, designFiles.Count > 0))
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.Invalid(new Dictionary<string, string[]> { ["linkedDesignServiceId"] = ["design_required"] }));
        }

        if (project.LastServiceNo >= 99)
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.Invalid(new Dictionary<string, string[]> { ["services"] = ["max_99"] }));
        }

        var now = clock.GetUtcNow();
        project.LastServiceNo++;
        project.UpdatedAt = now;
        var service = new ProjectServiceItem
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            ServiceNo = project.LastServiceNo,
            Reference = ProjectRules.ServiceReferenceOf(project.Reference, project.LastServiceNo),
            CatalogServiceId = catalogItem.Id,
            ServiceType = catalogItem.ServiceType,
            Status = ServiceStatuses.Draft,
            StatusChangedAt = now,
            LinkedDesignServiceId = linked?.Id,
            ClientNote = note,
            CreatedAt = now,
            CreatedBy = user.Id,
        };
        db.Set<ProjectServiceItem>().Add(service);
        var order = (short)await db.Set<ProjectReference>().CountAsync(r => r.ProjectId == projectId, ct);
        foreach (var file in designFiles)
        {
            db.Set<ProjectReference>().Add(new ProjectReference
            {
                Id = Guid.CreateVersion7(),
                ProjectId = projectId,
                Purpose = ReferencePurposes.ClientDesign,
                ProjectServiceId = service.Id,
                Kind = ReferenceKinds.File,
                FileId = file.Id,
                Title = file.OriginalName,
                SortOrder = order++,
            });
            file.ProjectId = projectId;
            file.AttachedAt = now;
        }

        if (isActive)
        {
            var code = ServiceTransitions.ForSubmission(service.ServiceType, service.LinkedDesignServiceId, linked?.Status);
            var change = changer.Change(service, code, StatusActor.Client(user.Id));
            if (change.IsFailure)
            {
                return Result.Failure<ServiceSummaryDto>(change.Error);
            }
        }

        audit.Record(user, new AuditEntry("PROJECT_SERVICE_ADDED", ServiceEntity, service.Id, After: new { service.Reference, catalogItem.Code, service.Status }, ProjectId: AuditProjectId(project)));
        var failure = await SaveAsync(ct);
        if (failure is not null)
        {
            return Result.Failure<ServiceSummaryDto>(failure);
        }

        return Result.Success(await ServiceDtoAsync(project, service.Id, ct));
    }

    /// <summary>Edits the note and design link of a service that is not assigned yet (FR-34, FR-26).</summary>
    public async Task<Result<ServiceSummaryDto>> UpdateServiceAsync(CurrentUser user, Guid projectId, Guid serviceId, UpdateServiceRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var project = await LoadOwnedAsync(user, projectId, ct);
        if (project is null)
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.NotFound);
        }

        if (ProjectRules.CheckEditable(project.Status, project.WorkStartedAt) is { } locked)
        {
            return Result.Failure<ServiceSummaryDto>(locked);
        }

        var service = await db.Set<ProjectServiceItem>().FirstOrDefaultAsync(s => s.Id == serviceId && s.ProjectId == projectId, ct);
        if (service is null)
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.ServiceNotFound);
        }

        if (!ServiceStatuses.IsBeforeAssignment(service.Status))
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.ServiceNotEditable);
        }

        var note = ProjectValidator.Clean(request?.Note);
        if (request is null || note is { Length: > 2000 })
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.Invalid(new Dictionary<string, string[]> { [request is null ? "body" : "note"] = [request is null ? "required" : "max_2000"] }));
        }

        ProjectServiceItem? linked = null;
        if (request.LinkedDesignServiceId is { } linkId)
        {
            if (service.ServiceType != ServiceTypes.Implementation)
            {
                return Result.Failure<ServiceSummaryDto>(ProjectErrors.Invalid(new Dictionary<string, string[]> { ["linkedDesignServiceId"] = ["only_for_implementation"] }));
            }

            linked = await FindLinkableDesignAsync(projectId, linkId, ct);
            if (linked is null)
            {
                return Result.Failure<ServiceSummaryDto>(ProjectErrors.DesignLinkInvalid);
            }

            if (await db.Set<ProjectReference>().AnyAsync(r => r.ProjectServiceId == serviceId && r.Purpose == ReferencePurposes.ClientDesign, ct))
            {
                return Result.Failure<ServiceSummaryDto>(ProjectErrors.Invalid(new Dictionary<string, string[]> { ["linkedDesignServiceId"] = ["link_or_own_design"] }));
            }
        }

        var before = new { service.ClientNote, service.LinkedDesignServiceId };
        service.ClientNote = note;
        service.LinkedDesignServiceId = linked?.Id;
        project.UpdatedAt = clock.GetUtcNow();
        audit.Record(user, new AuditEntry("PROJECT_SERVICE_UPDATED", ServiceEntity, service.Id, before, new { service.ClientNote, service.LinkedDesignServiceId }, ProjectId: AuditProjectId(project)));
        var failure = await SaveAsync(ct);
        return failure is not null ? Result.Failure<ServiceSummaryDto>(failure) : Result.Success(await ServiceDtoAsync(project, serviceId, ct));
    }

    /// <summary>Removes a DRAFT service of a draft project (hard delete, no history: architecture 11.6 M-1). Services that were linked to it lose the link.</summary>
    public async Task<Result> RemoveServiceAsync(CurrentUser user, Guid projectId, Guid serviceId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var project = await LoadOwnedAsync(user, projectId, ct);
        if (project is null)
        {
            return Result.Failure(ProjectErrors.NotFound);
        }

        var service = await db.Set<ProjectServiceItem>().FirstOrDefaultAsync(s => s.Id == serviceId && s.ProjectId == projectId, ct);
        if (service is null)
        {
            return Result.Failure(ProjectErrors.ServiceNotFound);
        }

        if (service.Status != ServiceStatuses.Draft)
        {
            return Result.Failure(ProjectErrors.ServiceNotDraft);
        }

        var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Set<ProjectServiceItem>().Where(s => s.LinkedDesignServiceId == serviceId).ExecuteUpdateAsync(u => u.SetProperty(s => s.LinkedDesignServiceId, (Guid?)null), ct);
        var references = await db.Set<ProjectReference>().Where(r => r.ProjectServiceId == serviceId).ToListAsync(ct);
        var fileIds = references.Where(r => r.FileId != null).Select(r => r.FileId!.Value).ToList();
        foreach (var file in await db.Set<FileRecord>().Where(f => fileIds.Contains(f.Id)).ToListAsync(ct))
        {
            file.DeleteRequestedAt = now;
        }

        db.Set<ProjectReference>().RemoveRange(references);
        db.Set<ProjectServiceItem>().Remove(service);
        project.UpdatedAt = now;
        audit.Record(user, new AuditEntry("PROJECT_SERVICE_REMOVED", ServiceEntity, service.Id, Before: new { service.Reference, service.Status }, ProjectId: AuditProjectId(project)));
        var failure = await SaveAsync(ct);
        if (failure is not null)
        {
            return Result.Failure(failure);
        }

        await tx.CommitAsync(ct);
        return Result.Success();
    }

    // ---------- references ----------

    /// <summary>Adds a reference file or link; with <c>serviceId</c> it is the client's own design for that implementation service (FR-30).</summary>
    public async Task<Result<ReferenceDto>> AddReferenceAsync(CurrentUser user, Guid projectId, AddReferenceRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var project = await LoadOwnedAsync(user, projectId, ct);
        if (project is null)
        {
            return Result.Failure<ReferenceDto>(ProjectErrors.NotFound);
        }

        if (ProjectRules.CheckEditable(project.Status, project.WorkStartedAt) is { } locked)
        {
            return Result.Failure<ReferenceDto>(locked);
        }

        var errors = ProjectValidator.ValidateReference(request);
        if (errors.Count > 0)
        {
            return Result.Failure<ReferenceDto>(ProjectErrors.Invalid(errors));
        }

        if (await db.Set<ProjectReference>().CountAsync(r => r.ProjectId == projectId, ct) >= MaxReferences)
        {
            return Result.Failure<ReferenceDto>(ProjectErrors.Invalid(new Dictionary<string, string[]> { ["references"] = [$"max_{MaxReferences}"] }));
        }

        var isDesign = request!.ServiceId is not null;
        if (isDesign)
        {
            var service = await db.Set<ProjectServiceItem>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.ServiceId && s.ProjectId == projectId, ct);
            if (service is null)
            {
                return Result.Failure<ReferenceDto>(ProjectErrors.ServiceNotFound);
            }

            if (!ServiceStatuses.IsBeforeAssignment(service.Status))
            {
                return Result.Failure<ReferenceDto>(ProjectErrors.ServiceNotEditable);
            }

            if (service.ServiceType != ServiceTypes.Implementation || service.LinkedDesignServiceId is not null)
            {
                return Result.Failure<ReferenceDto>(ProjectErrors.Invalid(new Dictionary<string, string[]> { ["serviceId"] = [service.LinkedDesignServiceId is not null ? "link_or_own_design" : "only_for_implementation"] }));
            }
        }

        var now = clock.GetUtcNow();
        FileRecord? file = null;
        if (request.FileId is { } fileId && fileId != Guid.Empty)
        {
            file = await files.FindAttachableAsync(user.Id, fileId, isDesign ? FilePurposes.ClientDesign : FilePurposes.ProjectReference, ct);
            if (file is null)
            {
                return Result.Failure<ReferenceDto>(ProjectErrors.Invalid(new Dictionary<string, string[]> { ["fileId"] = ["file_not_available"] }));
            }

            file.ProjectId = projectId;
            file.AttachedAt = now;
        }

        var reference = new ProjectReference
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            Purpose = isDesign ? ReferencePurposes.ClientDesign : ReferencePurposes.General,
            ProjectServiceId = request.ServiceId,
            Kind = file is null ? ReferenceKinds.Link : ReferenceKinds.File,
            FileId = file?.Id,
            Url = file is null ? request.Url!.Trim() : null,
            Title = ProjectValidator.Clean(request.Title) ?? file?.OriginalName,
            Note = ProjectValidator.Clean(request.Note),
            SortOrder = (short)await db.Set<ProjectReference>().CountAsync(r => r.ProjectId == projectId, ct),
        };
        db.Set<ProjectReference>().Add(reference);
        project.UpdatedAt = now;
        var failure = await SaveAsync(ct);
        return failure is not null
            ? Result.Failure<ReferenceDto>(failure)
            : Result.Success(new ReferenceDto(reference.Id, reference.Purpose, reference.ProjectServiceId, reference.Kind, reference.FileId, file?.OriginalName, reference.Url, reference.Title, reference.Note));
    }

    public async Task<Result> RemoveReferenceAsync(CurrentUser user, Guid projectId, Guid referenceId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var project = await LoadOwnedAsync(user, projectId, ct);
        if (project is null)
        {
            return Result.Failure(ProjectErrors.NotFound);
        }

        if (ProjectRules.CheckEditable(project.Status, project.WorkStartedAt) is { } locked)
        {
            return Result.Failure(locked);
        }

        var reference = await db.Set<ProjectReference>().FirstOrDefaultAsync(r => r.Id == referenceId && r.ProjectId == projectId, ct);
        if (reference is null)
        {
            return Result.Failure(ProjectErrors.ReferenceNotFound);
        }

        if (reference.ProjectServiceId is { } sid
            && await db.Set<ProjectServiceItem>().AnyAsync(s => s.Id == sid && !ServiceStatuses.IsBeforeAssignment(s.Status), ct))
        {
            return Result.Failure(ProjectErrors.ServiceNotEditable);
        }

        var now = clock.GetUtcNow();
        if (reference.FileId is { } fileId && await db.Set<FileRecord>().FirstOrDefaultAsync(f => f.Id == fileId, ct) is { } file)
        {
            file.DeleteRequestedAt = now;
        }

        db.Set<ProjectReference>().Remove(reference);
        project.UpdatedAt = now;
        var failure = await SaveAsync(ct);
        return failure is not null ? Result.Failure(failure) : Result.Success();
    }

    // ---------- helpers ----------

    /// <summary>Pure part of the submit check: what is missing before the project can leave DRAFT (FR-23, FR-30).</summary>
    public static Dictionary<string, string[]> SubmitProblems(
        Project project,
        IReadOnlyList<ProjectServiceItem> services,
        IReadOnlyDictionary<Guid, CatalogServiceItem> catalog,
        IReadOnlySet<Guid> servicesWithOwnDesign,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(servicesWithOwnDesign);
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(project.Title)) { errors["title"] = ["required"]; }
        if (project.PropertyTypeId is null) { errors["propertyTypeId"] = ["required"]; }
        if (project.CityId is null) { errors["cityId"] = ["required"]; }
        if (project.TotalAreaM2 is null) { errors["totalAreaM2"] = ["required"]; }
        if (string.IsNullOrWhiteSpace(project.Requirements)) { errors["requirements"] = ["required"]; }
        if (project.ExpectedCompletionDate is { } date && date <= today) { errors["expectedCompletionDate"] = ["must_be_future"]; }
        if (services.Count == 0) { errors["services"] = ["min_1"]; }

        foreach (var service in services)
        {
            var requirement = catalog.TryGetValue(service.CatalogServiceId, out var item) ? item.DesignRequirement : "NONE";
            if (ProjectRules.DesignInputMissing(service.ServiceType, requirement, service.LinkedDesignServiceId is not null, servicesWithOwnDesign.Contains(service.Id)))
            {
                errors[$"services.{service.Id}"] = ["design_required"];
            }
        }

        return errors;
    }

    /// <summary>References are stored upper-case ("PRJ-2026-000123-S02"), so a term typed from the start of one is a prefix search.</summary>
    internal static bool IsReferencePrefix(string term) => term.StartsWith("PRJ-", StringComparison.OrdinalIgnoreCase);

    internal static string ReferencePattern(string term)
        => IsReferencePrefix(term) ? EscapeLike(term.ToUpperInvariant()) + "%" : "%" + EscapeLike(term) + "%";

    private static string EscapeLike(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary>Audit rows of a draft carry no project_id (the draft may be deleted; audit_log keeps a foreign key to projects).</summary>
    private static Guid? AuditProjectId(Project project) => project.Status == ProjectStatuses.Draft ? null : project.Id;

    private static object Snapshot(Project p) => new { p.Reference, p.Title, p.Status, p.PropertyTypeId, p.CityId, p.TotalAreaM2, p.BudgetFromSar, p.BudgetToSar, p.ExpectedCompletionDate };

    private Task<Project?> LoadOwnedAsync(CurrentUser user, Guid id, CancellationToken ct)
        => db.Set<Project>().FirstOrDefaultAsync(p => p.Id == id && p.ClientId == user.Id, ct);

    private async Task<ProjectServiceItem?> FindLinkableDesignAsync(Guid projectId, Guid designServiceId, CancellationToken ct)
        => await db.Set<ProjectServiceItem>().AsNoTracking().FirstOrDefaultAsync(
            s => s.Id == designServiceId && s.ProjectId == projectId && s.ServiceType == ServiceTypes.Design && s.Status != ServiceStatuses.Cancelled, ct);

    private async Task<Dictionary<Guid, CatalogServiceItem>> CatalogByIdAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return await db.Set<CatalogServiceItem>().AsNoTracking().Where(c => list.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
    }

    private async Task<long> NextCounterAsync(string key, CancellationToken ct)
        => (await db.Database.SqlQuery<long>($"""
            INSERT INTO app.reference_counters (counter_key, last_value) VALUES ({key}, 1)
            ON CONFLICT (counter_key) DO UPDATE SET last_value = app.reference_counters.last_value + 1
            RETURNING last_value AS "Value"
            """).ToListAsync(ct)).Single();

    private static void Apply(Project p, ProjectRequest r)
    {
        p.Title = ProjectValidator.Clean(r.Title)!;
        p.PropertyTypeId = r.PropertyTypeId;
        p.CityId = r.CityId;
        p.District = ProjectValidator.Clean(r.District);
        p.AddressText = ProjectValidator.Clean(r.AddressText);
        p.LocationLat = r.LocationLat;
        p.LocationLng = r.LocationLng;
        p.TotalAreaM2 = r.TotalAreaM2;
        p.Floors = (short?)r.Floors;
        p.Requirements = ProjectValidator.Clean(r.Requirements);
        p.StyleNotes = ProjectValidator.Clean(r.StyleNotes);
        p.ProductNotes = ProjectValidator.Clean(r.ProductNotes);
        p.BudgetFromSar = r.BudgetFromSar;
        p.BudgetToSar = r.BudgetToSar;
        p.ExpectedCompletionDate = r.ExpectedCompletionDate;
    }

    /// <summary>Replaces the spaces and styles of the project with the lists of the request.</summary>
    private void ReplaceChildren(Project project, ProjectRequest request, List<ProjectSpace> oldSpaces, List<ProjectStyle> oldStyles)
    {
        db.Set<ProjectSpace>().RemoveRange(oldSpaces);
        db.Set<ProjectStyle>().RemoveRange(oldStyles);
        short order = 0;
        foreach (var space in request.Spaces ?? [])
        {
            db.Set<ProjectSpace>().Add(new ProjectSpace
            {
                Id = Guid.CreateVersion7(),
                ProjectId = project.Id,
                SpaceTypeId = space.SpaceTypeId,
                Count = (short)space.Count,
                AreaM2 = space.AreaM2,
                Notes = ProjectValidator.Clean(space.Notes),
                SortOrder = order++,
            });
        }

        foreach (var styleId in (request.StyleIds ?? []).Distinct())
        {
            db.Set<ProjectStyle>().Add(new ProjectStyle { ProjectId = project.Id, DesignStyleId = styleId });
        }
    }

    /// <summary>Property type, city, space types and styles must exist and be active (a value the project already holds is accepted as it is).</summary>
    private async Task CheckLookupsAsync(ProjectRequest request, Project? existing, Dictionary<string, string[]> errors, CancellationToken ct)
    {
        if (request.PropertyTypeId is { } pt && pt != existing?.PropertyTypeId
            && !await db.Set<PropertyType>().AnyAsync(x => x.Id == pt && x.IsActive, ct))
        {
            errors["propertyTypeId"] = ["unknown"];
        }

        if (request.CityId is { } city && city != existing?.CityId && !await db.Set<City>().AnyAsync(x => x.Id == city && x.IsActive, ct))
        {
            errors["cityId"] = ["unknown"];
        }

        var spaceIds = (request.Spaces ?? []).Select(s => s.SpaceTypeId).Distinct().ToList();
        if (spaceIds.Count > 0)
        {
            var found = await db.Set<SpaceType>().Where(x => spaceIds.Contains(x.Id) && x.IsActive).Select(x => x.Id).ToListAsync(ct);
            if (found.Count != spaceIds.Count)
            {
                errors["spaces"] = ["unknown_space_type"];
            }
        }

        var styleIds = (request.StyleIds ?? []).Distinct().ToList();
        if (styleIds.Count > 0)
        {
            var found = await db.Set<DesignStyle>().Where(x => styleIds.Contains(x.Id) && x.IsActive).Select(x => x.Id).ToListAsync(ct);
            if (found.Count != styleIds.Count)
            {
                errors["styleIds"] = ["unknown_style"];
            }
        }
    }

    /// <summary>Saves the unit of work; maps a lost update to 409 <c>status_changed</c> and the BR-05 index to 422 <c>service_already_requested</c>.</summary>
    private async Task<Error?> SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return ProjectErrors.StatusChanged;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_project_services__project_catalog" })
        {
            return ProjectErrors.ServiceAlreadyRequested;
        }
    }

    // ---------- DTO building ----------

    private async Task<ProjectDetailDto> BuildDetailAsync(Project p, CancellationToken ct, ServiceViewer? viewer = null)
    {
        viewer ??= ServiceViewer.Client;
        var city = p.CityId is { } cid
            ? await db.Set<City>().AsNoTracking().Where(c => c.Id == cid).Select(c => new { c.NameAr, c.NameEn }).FirstOrDefaultAsync(ct)
            : null;
        var spaces = await db.Set<ProjectSpace>().AsNoTracking().Where(s => s.ProjectId == p.Id).OrderBy(s => s.SortOrder)
            .Select(s => new SpaceDto(s.Id, s.SpaceTypeId, s.Count, s.AreaM2, s.Notes)).ToListAsync(ct);
        var styleIds = await db.Set<ProjectStyle>().AsNoTracking().Where(s => s.ProjectId == p.Id).Select(s => s.DesignStyleId).ToListAsync(ct);
        var references = await (from r in db.Set<ProjectReference>().AsNoTracking()
                                join f in db.Set<FileRecord>() on r.FileId equals f.Id into fj
                                from f in fj.DefaultIfEmpty()
                                where r.ProjectId == p.Id
                                orderby r.SortOrder
                                select new ReferenceDto(r.Id, r.Purpose, r.ProjectServiceId, r.Kind, r.FileId, f != null ? f.OriginalName : null, r.Url, r.Title, r.Note)).ToListAsync(ct);
        var services = await ServiceDtosAsync(p, null, ct, viewer);
        var version = db.Entry(p).State == EntityState.Detached ? await ProjectVersionAsync(p.Id, ct) : db.Entry(p).Property<uint>("xmin").CurrentValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new ProjectDetailDto(
            p.Id, p.Reference, p.Title, p.Status, p.PropertyTypeId, p.CityId, city?.NameAr, city?.NameEn, p.District, p.AddressText, p.LocationLat, p.LocationLng,
            p.TotalAreaM2, p.Floors, p.Requirements, p.StyleNotes, p.ProductNotes, p.BudgetFromSar, p.BudgetToSar, p.ExpectedCompletionDate,
            spaces, styleIds, services, references, viewer.Role == StatusActor.ClientRole && ProjectRules.CheckEditable(p.Status, p.WorkStartedAt) is null, p.SubmittedAt, p.CreatedAt, p.UpdatedAt, version);
    }

    private async Task<string> ProjectVersionAsync(Guid id, CancellationToken ct)
        => (await db.Set<Project>().AsNoTracking().Where(p => p.Id == id).Select(p => EF.Property<uint>(p, "xmin")).FirstAsync(ct)).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private async Task<ServiceSummaryDto> ServiceDtoAsync(Project p, Guid serviceId, CancellationToken ct)
        => (await ServiceDtosAsync(p, serviceId, ct)).Single();

    private async Task<List<ServiceSummaryDto>> ServiceDtosAsync(Project p, Guid? only, CancellationToken ct, ServiceViewer? viewer = null)
    {
        viewer ??= ServiceViewer.Client;
        var viewerId = viewer.UserId;
        var onlyMine = viewer.Role == StatusActor.FreelancerRole;
        var former = onlyMine && only == null ? await FormerServiceIdsAsync(viewerId, p.Id, ct) : [];
        var rows = await (from s in db.Set<ProjectServiceItem>().AsNoTracking()
                          join c in db.Set<CatalogServiceItem>() on s.CatalogServiceId equals c.Id
                          where s.ProjectId == p.Id && (only == null || s.Id == only) && (!onlyMine || only != null || s.CurrentFreelancerId == viewerId || former.Contains(s.Id))
                          orderby s.ServiceNo
                          select new { s, c, Version = EF.Property<uint>(s, "xmin") }).ToListAsync(ct);
        return (await ToDtosAsync(rows.Select(r => (r.s, r.c, p, r.Version)).ToList(), viewer, ct));
    }

    /// <summary>Builds the audience-shaped DTOs: freelancer names, offer age, allowed actions (never computed by the apps).</summary>
    internal async Task<List<ServiceSummaryDto>> ToDtosAsync(IReadOnlyList<(ProjectServiceItem s, CatalogServiceItem c, Project p, uint version)> rows, ServiceViewer viewer, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var freelancerIds = rows.Where(r => r.s.CurrentFreelancerId != null).Select(r => r.s.CurrentFreelancerId!.Value).Distinct().ToList();
        var names = freelancerIds.Count == 0
            ? []
            : await db.Set<AppUser>().AsNoTracking().Where(u => freelancerIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        // P6M1-1: which COMPLETED services already have a rating (table owned by Assignments; read-only, parameterized).
        var completedIds = rows.Where(r => r.s.Status == ServiceStatuses.Completed).Select(r => r.s.Id).ToArray();
        var ratedIds = completedIds.Length == 0
            ? []
            : (await db.Database.SqlQuery<Guid>($"select project_service_id as \"Value\" from app.ratings where project_service_id = any({completedIds})").ToListAsync(ct)).ToHashSet();
        return rows.Select(r =>
        {
            var (s, c, p, version) = r;
            var isAssigned = s.CurrentFreelancerId == viewer.UserId;
            var actions = new List<string>();
            if (viewer.Role == StatusActor.ClientRole)
            {
                if (ProjectRules.CheckEditable(p.Status, p.WorkStartedAt) is null && ServiceStatuses.IsBeforeAssignment(s.Status))
                {
                    actions.Add("update");
                }

                if (s.Status == ServiceStatuses.Draft)
                {
                    actions.Add("remove");
                }
            }

            // B3-BUG-04: ratings are admin-only; only the client (who rates) learns that a rating exists. Others always get false.
            var rated = viewer.Role == StatusActor.ClientRole && ratedIds.Contains(s.Id);
            actions.AddRange(ServiceRules.AllowedActions(viewer.Role, isAssigned, s.Status, s.IsHandoverOffer, s.ServiceType, s.RevisionsUsed, s.RevisionsAllowed)
                .Where(a => !(rated && a == "rate")));
            var showFreelancer = s.CurrentFreelancerId is { } fid && viewer.Role switch
            {
                StatusActor.AdminRole => true,
                StatusActor.FreelancerRole => fid == viewer.UserId,
                _ => ServiceRules.ClientMaySeeFreelancer(s.Status, fid),   // BR-28
            };
            var freelancer = showFreelancer
                ? new FreelancerRefDto(s.CurrentFreelancerId!.Value, names.GetValueOrDefault(s.CurrentFreelancerId.Value))
                : null;
            var offerVisible = viewer.Role != StatusActor.ClientRole && s.Status == ServiceStatuses.PendingAcceptance;
            return new ServiceSummaryDto(
                s.Id, s.Reference, p.Id, p.Reference, p.Title, p.CityId,
                new CatalogServiceRefDto(c.Id, c.Code, c.NameAr, c.NameEn, Pascal(c.ServiceType)),
                s.Status, s.IsHandoverOffer, s.LinkedDesignServiceId, freelancer,
                s.SubmittedAt, s.StatusChangedAt > p.UpdatedAt ? s.StatusChangedAt : p.UpdatedAt,
                ServiceRules.NeedsMyAction(viewer.Role, isAssigned, s.Status), actions, s.ClientNote,
                s.RevisionsUsed, s.RevisionsAllowed, version.ToString(System.Globalization.CultureInfo.InvariantCulture),
                offerVisible ? s.StatusChangedAt : null,
                viewer.Role != StatusActor.ClientRole && ServiceRules.ReminderDue(s.Status, s.StatusChangedAt, now),
                rated);
        }).ToList();
    }

    /// <summary>One service as the caller may see it, or a failure (404 when it is not theirs). Used by every service endpoint.</summary>
    public async Task<Result<ServiceSummaryDto>> GetServiceAsync(CurrentUser user, Guid serviceId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var viewer = ServiceViewer.From(user);
        var service = await db.Set<ProjectServiceItem>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId, ct);
        if (service is null || service.Status == ServiceStatuses.Draft)
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.ServiceNotFound);
        }

        Project? project;
        if (viewer.Role == StatusActor.FreelancerRole && service.CurrentFreelancerId != user.Id)
        {
            // UAT-07 / decision 2026-12-22: a reassigned freelancer keeps read-only access while they have a delivered (non-draft) round here.
            // The table belongs to Assignments, so it is read with parameterized SQL (as the ratings are). Actions stay refused by the workflow (404).
            var formerId = user.Id;
            var hadRounds = await db.Database.SqlQuery<Guid>($"select id as \"Value\" from app.delivery_rounds where project_service_id = {serviceId} and freelancer_id = {formerId} and status <> 'DRAFT'")
                .AnyAsync(ct);
            project = hadRounds ? await db.Set<Project>().AsNoTracking().FirstOrDefaultAsync(p => p.Id == service.ProjectId, ct) : null;
        }
        else
        {
            project = await ScopeProjects(user).FirstOrDefaultAsync(p => p.Id == service.ProjectId, ct);
        }

        if (project is null)
        {
            return Result.Failure<ServiceSummaryDto>(ProjectErrors.ServiceNotFound);
        }

        return Result.Success((await ServiceDtosAsync(project, serviceId, ct, viewer)).Single());
    }

    /// <summary>
    /// <c>GET /services</c> (G1) and the admin queue: paged service summaries. A client sees their own, a freelancer the services currently
    /// offered or assigned to them, an admin everything that was submitted. <paramref name="query"/> filters; the sort is
    /// <c>-updatedAt</c> (default), <c>submittedAt</c> or <c>offerSentAt</c> (oldest first).
    /// </summary>
    public async Task<Result<PagedResult<ServiceSummaryDto>>> ListServicesAsync(CurrentUser user, ServiceListQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(query);
        var errors = new Dictionary<string, string[]>();
        var statuses = (query.Status ?? []).SelectMany(x => x.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(x => x.ToUpperInvariant()).ToList();
        if (statuses.Any(x => x == ServiceStatuses.Draft || !ServiceStatuses.All.Contains(x)))
        {
            errors["status"] = ["invalid"];
        }

        var type = query.CatalogServiceType?.Trim().ToUpperInvariant();
        if (type is not null and not (ServiceTypes.Design or ServiceTypes.Implementation))
        {
            errors["catalogServiceType"] = ["invalid"];
        }

        var sort = query.Sort?.Trim() ?? "-updatedAt";
        if (sort is not ("-updatedAt" or "submittedAt" or "offerSentAt" or "statusChangedAt"))
        {
            errors["sort"] = ["invalid"];
        }

        if (query.Page < 1) { errors["page"] = ["min_1"]; }
        if (query.PageSize is < 1 or > MaxPageSize) { errors["pageSize"] = ["range_1_100"]; }
        if (errors.Count > 0)
        {
            return Result.Failure<PagedResult<ServiceSummaryDto>>(ProjectErrors.Invalid(errors));
        }

        var userId = user.Id;
        var viewer = ServiceViewer.From(user);
        var services = db.Set<ProjectServiceItem>().AsNoTracking().Where(s => s.Status != ServiceStatuses.Draft);
        var projects = db.Set<Project>().AsNoTracking();
        var q = from s in services
                join p in projects on s.ProjectId equals p.Id
                join c in db.Set<CatalogServiceItem>() on s.CatalogServiceId equals c.Id
                select new { s, p, c };
        q = viewer.Role switch
        {
            StatusActor.AdminRole => q,
            StatusActor.FreelancerRole => q.Where(x => x.s.CurrentFreelancerId == userId),
            _ => q.Where(x => x.p.ClientId == userId),
        };
        if (statuses.Count > 0) { q = q.Where(x => statuses.Contains(x.s.Status)); }
        if (query.ProjectId is { } projectId) { q = q.Where(x => x.s.ProjectId == projectId); }
        if (type is not null) { q = q.Where(x => x.s.ServiceType == type); }
        if (query.CatalogServiceId is { } catalogId) { q = q.Where(x => x.s.CatalogServiceId == catalogId); }
        if (query.CityId is { } cityId) { q = q.Where(x => x.p.CityId == cityId); }
        if (query.IsHandoverOffer is { } handover) { q = q.Where(x => x.s.IsHandoverOffer == handover); }
        if (viewer.Role == StatusActor.AdminRole && query.FreelancerId is { } fid) { q = q.Where(x => x.s.CurrentFreelancerId == fid); }
        if (viewer.Role != StatusActor.ClientRole && query.ReminderDue == true)
        {
            var cutoff = clock.GetUtcNow().AddHours(-48);
            q = q.Where(x => x.s.Status == ServiceStatuses.PendingAcceptance && x.s.StatusChangedAt <= cutoff);
        }

        if (query.Past is { } past)
        {
            q = past
                ? q.Where(x => x.s.Status == ServiceStatuses.Completed || x.s.Status == ServiceStatuses.Cancelled)
                : q.Where(x => x.s.Status != ServiceStatuses.Completed && x.s.Status != ServiceStatuses.Cancelled);
        }

        if (query.RevisionLimit == true && viewer.Role == StatusActor.AdminRole)
        {
            q = q.Where(x => (x.s.Status == ServiceStatuses.Delivered || x.s.Status == ServiceStatuses.Revision) && x.s.RevisionsUsed >= x.s.RevisionsAllowed);
        }

        if (query.UpdatedFrom is { } updatedFrom) { q = q.Where(x => x.s.StatusChangedAt >= updatedFrom); }
        if (query.UpdatedTo is { } updatedTo) { q = q.Where(x => x.s.StatusChangedAt <= updatedTo); }
        if (query.Unrated == true && viewer.Role == StatusActor.ClientRole)
        {
            // completed services of the caller's projects without a rating (the Ratings table belongs to the Assignments module: raw SQL, as below)
            var unratedIds = await db.Database.SqlQuery<Guid>($"""
                select s.id as "Value" from app.project_services s join app.projects p on p.id = s.project_id
                where p.client_id = {userId} and s.status = 'COMPLETED' and not exists (select 1 from app.ratings r where r.project_service_id = s.id)
                """).ToListAsync(ct);
            q = q.Where(x => unratedIds.Contains(x.s.Id));
        }

        var term = query.Q?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = ReferencePattern(term);
            // Q6 (DBA P5M2-4): a service reference starts with its project reference ("PRJ-2026-000123-S02"), so one ILIKE on the service column
            // finds both and can use ix_project_services__reference_trgm; the old OR across the two tables forced a scan of both.
            // B5: a term that starts like a reference ("PRJ-...") is a prefix search (range scan on a varchar_pattern_ops index); other terms keep the contains search.
            // The branch is outside the lambda on purpose: a bool parameter inside would become a CASE and defeat the index.
            q = IsReferencePrefix(term) ? q.Where(x => EF.Functions.Like(x.s.Reference, pattern)) : q.Where(x => EF.Functions.ILike(x.s.Reference, pattern));
        }

        // Q1b (DBA p5 M2): when no filter needs the project or catalog tables, count the services alone (the NOT NULL foreign keys make the joins
        // irrelevant to the count), so the partial queue index can serve it.
        int total;
        if (viewer.Role != StatusActor.ClientRole && query.CityId is null
            && query.Past is null && query.RevisionLimit is null && query.UpdatedFrom is null && query.UpdatedTo is null)
        {
            var sq = services;
            if (!string.IsNullOrEmpty(term))
            {
                var termPattern = ReferencePattern(term);
                sq = IsReferencePrefix(term) ? sq.Where(s => EF.Functions.Like(s.Reference, termPattern)) : sq.Where(s => EF.Functions.ILike(s.Reference, termPattern));
            }

            if (statuses.Count > 0) { sq = sq.Where(s => statuses.Contains(s.Status)); }
            if (query.ProjectId is { } pid) { sq = sq.Where(s => s.ProjectId == pid); }
            if (type is not null) { sq = sq.Where(s => s.ServiceType == type); }
            if (query.CatalogServiceId is { } cid) { sq = sq.Where(s => s.CatalogServiceId == cid); }
            if (query.IsHandoverOffer is { } ho) { sq = sq.Where(s => s.IsHandoverOffer == ho); }
            if (viewer.Role == StatusActor.FreelancerRole) { sq = sq.Where(s => s.CurrentFreelancerId == userId); }
            if (viewer.Role == StatusActor.AdminRole && query.FreelancerId is { } fid2) { sq = sq.Where(s => s.CurrentFreelancerId == fid2); }
            if (query.ReminderDue == true)
            {
                var cutoff2 = clock.GetUtcNow().AddHours(-48);
                sq = sq.Where(s => s.Status == ServiceStatuses.PendingAcceptance && s.StatusChangedAt <= cutoff2);
            }

            total = await sq.CountAsync(ct);
        }
        else
        {
            total = await q.CountAsync(ct);
        }

        var ordered = sort switch
        {
            "submittedAt" => q.OrderBy(x => x.s.SubmittedAt).ThenBy(x => x.s.Id),
            "offerSentAt" or "statusChangedAt" => q.OrderBy(x => x.s.StatusChangedAt).ThenBy(x => x.s.Id),
            _ => q.OrderByDescending(x => x.s.StatusChangedAt).ThenByDescending(x => x.s.Id),
        };
        var rows = await ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(x => new { x.s, x.c, x.p, Version = EF.Property<uint>(x.s, "xmin") }).ToListAsync(ct);
        var items = await ToDtosAsync(rows.Select(r => (r.s, r.c, r.p, r.Version)).ToList(), viewer, ct);
        return Result.Success(new PagedResult<ServiceSummaryDto>(items, query.Page, query.PageSize, total));
    }

    private static string Pascal(string value) => value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..].ToLowerInvariant();
}
