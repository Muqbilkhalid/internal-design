using Microsoft.EntityFrameworkCore;
using Platform.Modules.Assignments.Domain;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Projects.Application;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Assignments.Application;

public sealed record ClientCountsDto(int ActiveProjects, int ServicesInProgress, int CompletedServices);

public sealed record DraftProjectDto(Guid ProjectId, string Title, DateTimeOffset UpdatedAt, int CompletedSteps);

/// <summary><c>GET /dashboard/client</c> (G12). <c>ProjectsByStatus</c> and <c>ServicesAwaitingClient</c> are the summary of FR-65 / B4.</summary>
public sealed record ClientDashboardDto(
    IReadOnlyList<ServiceSummaryDto> NeedsMyAction,
    IReadOnlyList<DraftProjectDto> Drafts,
    IReadOnlyList<ServiceSummaryDto> ToRate,
    ClientCountsDto Counts,
    IReadOnlyDictionary<string, int> ProjectsByStatus,
    int ServicesAwaitingClient,
    int UnreadMessages);

public sealed record FreelancerCountsDto(int PendingOffers, int Active, int AwaitingClient, int Completed, int CompletedThisMonth);

/// <summary><c>GET /dashboard/freelancer</c> (G12, FR-68). No rating field: freelancers never see ratings (DA-06).</summary>
public sealed record FreelancerDashboardDto(
    IReadOnlyList<ServiceSummaryDto> PendingOffers,
    IReadOnlyList<ServiceSummaryDto> NeedsMyAction,
    IReadOnlyList<ServiceSummaryDto> WaitingOnClient,
    FreelancerCountsDto Counts,
    int UnreadMessages);

public sealed record AdminTilesDto(
    int SubmittedWaiting, int OffersOlderThan48h, int RevisionLimitCases, int ClientsInactiveOver3Days, int OnHold, int PendingHandoverApprovals);

public sealed record WorkloadItemDto(Guid FreelancerId, string DisplayName, IReadOnlyList<string> WorkRoles, int Active, int PendingOffers, decimal? AverageRating, int RatingsCount);

/// <summary><c>GET /admin/dashboard</c> (G12, FR-67). Ratings are visible to admins only.</summary>
public sealed record AdminDashboardDto(
    AdminTilesDto Tiles,
    IReadOnlyDictionary<string, int> ServicesByStatus,
    IReadOnlyList<ServiceSummaryDto> OldestSubmitted,
    IReadOnlyList<ServiceSummaryDto> OffersOlderThan48h,
    IReadOnlyList<ServiceSummaryDto> RevisionLimitCases,
    IReadOnlyList<WorkloadItemDto> Workload,
    int UnreadMessages);

/// <summary>
/// The three dashboards (B4 M2, FR-67, FR-68, G12). Read-only. Every list is a <see cref="ProjectsService.ListServicesAsync"/> call made as the caller,
/// so the role scope (own services, own offers, all submitted) and the hidden-name rules are the ones of the service lists; the counters are
/// grouped counts on <c>project_services</c> (indexed by status).
/// </summary>
public sealed class DashboardService(AppDbContext db, ProjectsService projects, TimeProvider clock, IProjectChatInfoProvider? chat = null)
{
    public const int ListSize = 10;
    public const int WorkloadLimit = 200;

    private static readonly string[] ClientActionStatuses = [ServiceStatuses.AwaitingClient, ServiceStatuses.Delivered, ServiceStatuses.PendingClientApproval];
    private static readonly string[] InProgressStatuses = [ServiceStatuses.InProgress, ServiceStatuses.Revision, ServiceStatuses.AwaitingClient, ServiceStatuses.Delivered, ServiceStatuses.PendingClientApproval, ServiceStatuses.OnHold];

    // ---------- client ----------

    public async Task<ClientDashboardDto> ClientAsync(CurrentUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var me = user.Id;
        var needs = await ListAsync(user, new ServiceListQuery(Status: ClientActionStatuses, PageSize: ListSize), ct);
        var toRate = await ListAsync(user, new ServiceListQuery(Unrated: true, PageSize: ListSize), ct);

        var projectCounts = await db.Set<Project>().AsNoTracking().Where(p => p.ClientId == me)
            .GroupBy(p => p.Status).Select(g => new { Key = g.Key, Count = g.Count() }).ToListAsync(ct);
        var byStatus = ProjectStatuses.All.ToDictionary(s => s, s => projectCounts.FirstOrDefault(c => c.Key == s)?.Count ?? 0);
        var serviceCounts = await (from s in db.Set<ProjectServiceItem>().AsNoTracking()
                                   join p in db.Set<Project>() on s.ProjectId equals p.Id
                                   where p.ClientId == me && s.Status != ServiceStatuses.Draft
                                   group s by s.Status into g
                                   select new { Key = g.Key, Count = g.Count() }).ToListAsync(ct);
        int Of(params string[] statuses) => serviceCounts.Where(c => statuses.Contains(c.Key)).Sum(c => c.Count);

        var drafts = await db.Set<Project>().AsNoTracking().Where(p => p.ClientId == me && p.Status == ProjectStatuses.Draft)
            .OrderByDescending(p => p.UpdatedAt).Take(ListSize)
            .Select(p => new
            {
                p.Id,
                p.Title,
                p.UpdatedAt,
                Basics = p.PropertyTypeId != null && p.CityId != null,
                Details = p.BudgetFromSar != null || p.BudgetToSar != null || p.Requirements != null,
                Spaces = db.Set<ProjectSpace>().Any(s => s.ProjectId == p.Id),
                Services = db.Set<ProjectServiceItem>().Any(s => s.ProjectId == p.Id),
            }).ToListAsync(ct);
        // completedSteps (assumption): the title is always there, then property + city, spaces, services and budget / requirements, one step each (max 5).
        var draftDtos = drafts.Select(d => new DraftProjectDto(d.Id, d.Title, d.UpdatedAt, 1 + (d.Basics ? 1 : 0) + (d.Spaces ? 1 : 0) + (d.Services ? 1 : 0) + (d.Details ? 1 : 0))).ToList();

        return new ClientDashboardDto(
            needs, draftDtos, toRate,
            new ClientCountsDto(byStatus[ProjectStatuses.Active], Of(ServiceStatuses.InProgress, ServiceStatuses.Revision), Of(ServiceStatuses.Completed)),
            byStatus, Of(ClientActionStatuses), await UnreadAsync(user, ct));
    }

    // ---------- freelancer ----------

    public async Task<FreelancerDashboardDto> FreelancerAsync(CurrentUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var me = user.Id;
        var offers = await ListAsync(user, new ServiceListQuery(Status: [ServiceStatuses.PendingAcceptance], Sort: "offerSentAt", PageSize: ListSize), ct);
        var needs = await ListAsync(user, new ServiceListQuery(Status: [ServiceStatuses.InProgress, ServiceStatuses.Revision], PageSize: ListSize), ct);
        var waiting = await ListAsync(user, new ServiceListQuery(Status: ClientActionStatuses, PageSize: ListSize), ct);

        var counts = await db.Set<ProjectServiceItem>().AsNoTracking().Where(s => s.CurrentFreelancerId == me && s.Status != ServiceStatuses.Draft)
            .GroupBy(s => s.Status).Select(g => new { Key = g.Key, Count = g.Count() }).ToListAsync(ct);
        int Of(params string[] statuses) => counts.Where(c => statuses.Contains(c.Key)).Sum(c => c.Count);
        var now = clock.GetUtcNow();
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var completedThisMonth = await db.Set<ProjectServiceItem>().AsNoTracking()
            .CountAsync(s => s.CurrentFreelancerId == me && s.Status == ServiceStatuses.Completed && s.CompletedAt >= monthStart, ct);

        return new FreelancerDashboardDto(
            offers, needs, waiting,
            new FreelancerCountsDto(Of(ServiceStatuses.PendingAcceptance), Of(InProgressStatuses), Of(ClientActionStatuses), Of(ServiceStatuses.Completed), completedThisMonth),
            await UnreadAsync(user, ct));
    }

    // ---------- admin ----------

    public async Task<AdminDashboardDto> AdminAsync(CurrentUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var now = clock.GetUtcNow();
        var offerCutoff = now.AddHours(-48);
        var inactiveCutoff = now.AddHours(-72);

        var services = db.Set<ProjectServiceItem>().AsNoTracking().Where(s => s.Status != ServiceStatuses.Draft);
        // P7M3-1/-2/-3: counts per status, waiting clients and workload come from tables kept by triggers (migration B4AdminAggregates)
        var byStatusRows = await db.Set<ServiceStatusCount>().AsNoTracking().Where(c => c.Status != ServiceStatuses.Draft && c.ServicesCount > 0)
            .Select(c => new { Key = c.Status, Count = c.ServicesCount }).ToListAsync(ct);
        var byStatus = ServiceStatuses.All.Where(s => s != ServiceStatuses.Draft).ToDictionary(s => s, s => byStatusRows.FirstOrDefault(c => c.Key == s)?.Count ?? 0);

        var olderOffers = await services.CountAsync(s => s.Status == ServiceStatuses.PendingAcceptance && s.StatusChangedAt <= offerCutoff, ct);
        var limitCases = await services.CountAsync(s => (s.Status == ServiceStatuses.Delivered || s.Status == ServiceStatuses.Revision) && s.RevisionsUsed >= s.RevisionsAllowed, ct);
        var inactiveClients = await db.Set<ClientWaitService>().AsNoTracking().Where(w => w.WaitingSince <= inactiveCutoff).Select(w => w.ClientId).Distinct().CountAsync(ct);

        var oldest = await ListAsync(user, new ServiceListQuery(Status: [ServiceStatuses.Submitted], Sort: "submittedAt", PageSize: 5), ct);
        var offerList = await ListAsync(user, new ServiceListQuery(Status: [ServiceStatuses.PendingAcceptance], ReminderDue: true, Sort: "offerSentAt", PageSize: ListSize), ct);
        var limitList = await ListRevisionLimitCasesAsync(user, ct);

        var people = await (from u in db.Set<AppUser>().AsNoTracking()
                            where u.Status == UserStatus.Active
                                  && db.Set<RoleGrant>().Any(g => g.UserId == u.Id && g.Role == "FREELANCER" && g.RevokedAt == null)
                            select new { u.Id, u.FullName }).ToListAsync(ct);
        var ids = people.Select(p => p.Id).ToList();
        // maintained workload and rating-summary tables (not the grouped view / all assignments: 0.8-1.4 s on the load data)
        var load = await db.Set<FreelancerWorkload>().AsNoTracking()
            .Where(w => ids.Contains(w.FreelancerId))
            .Select(w => new { Id = w.FreelancerId, Open = w.OpenWorkload, Pending = w.PendingOffers })
            .ToDictionaryAsync(x => x.Id, ct);
        var summaries = await db.Set<FreelancerRatingSummary>().AsNoTracking().Where(r => ids.Contains(r.FreelancerId)).ToDictionaryAsync(r => r.FreelancerId, ct);
        var roles = await db.Set<FreelancerWorkRole>().AsNoTracking().Where(w => ids.Contains(w.FreelancerId)).ToListAsync(ct);
        var workload = people.Select(p =>
            {
                load.TryGetValue(p.Id, out var l);
                summaries.TryGetValue(p.Id, out var r);
                return new WorkloadItemDto(p.Id, p.FullName, roles.Where(w => w.FreelancerId == p.Id).Select(w => w.WorkRole).Order().ToList(),
                    l?.Open ?? 0, l?.Pending ?? 0, r?.AvgRating, r?.RatingsCount ?? 0);
            })
            .OrderByDescending(w => w.Active).ThenByDescending(w => w.PendingOffers).ThenBy(w => w.DisplayName).Take(WorkloadLimit).ToList();

        return new AdminDashboardDto(
            new AdminTilesDto(byStatus[ServiceStatuses.Submitted], olderOffers, limitCases, inactiveClients, byStatus[ServiceStatuses.OnHold], byStatus[ServiceStatuses.PendingClientApproval]),
            byStatus, oldest, offerList, limitList, workload, await UnreadAsync(user, ct));
    }

    // ---------- helpers ----------

    private async Task<IReadOnlyList<ServiceSummaryDto>> ListAsync(CurrentUser user, ServiceListQuery query, CancellationToken ct)
    {
        var result = await projects.ListServicesAsync(user, query, ct);
        return result.IsSuccess ? result.Value.Items : [];
    }

    /// <summary>The revision-limit cases (<c>revisionsUsed &gt;= revisionsAllowed</c> in DELIVERED or REVISION), oldest first, as service summaries.</summary>
    private Task<IReadOnlyList<ServiceSummaryDto>> ListRevisionLimitCasesAsync(CurrentUser user, CancellationToken ct)
        => ListAsync(user, new ServiceListQuery(RevisionLimit: true, Sort: "statusChangedAt", PageSize: ListSize), ct);

    private async Task<int> UnreadAsync(CurrentUser user, CancellationToken ct) => chat is null ? 0 : await chat.UnreadTotalAsync(user, ct);
}
