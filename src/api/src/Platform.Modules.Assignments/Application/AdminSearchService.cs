using Microsoft.EntityFrameworkCore;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Projects.Application;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Assignments.Application;

public sealed record SearchProjectHit(Guid Id, string Reference, string Title, string Status);

public sealed record SearchServiceHit(Guid Id, string Reference, Guid ProjectId, string ProjectReference, string Status);

public sealed record SearchPersonHit(Guid Id, string FullName, string Status);

/// <summary>Grouped result of the admin global search (FR-67, Q-UX-5): at most <c>limit</c> hits per group.</summary>
public sealed record AdminSearchDto(
    string Query,
    IReadOnlyList<SearchProjectHit> Projects,
    IReadOnlyList<SearchServiceHit> Services,
    IReadOnlyList<SearchPersonHit> Clients,
    IReadOnlyList<SearchPersonHit> Freelancers);

/// <summary>
/// The admin top-bar search over project and service references and client / freelancer names. Each table is searched on its own
/// (one trigram index each, no OR across tables: DBA P5M2-4 / Q6) and the small groups are returned side by side. Arabic is normalized in the
/// application with <see cref="SearchText"/> and compared with the stored <c>*_search</c> columns. Drafts are never found.
/// </summary>
public sealed class AdminSearchService(AppDbContext db)
{
    public const int MinLength = 2;
    public const int MaxLength = 100;
    public const int DefaultLimit = 5;
    public const int MaxLimit = 10;

    public async Task<Result<AdminSearchDto>> SearchAsync(string? q, int? limit, CancellationToken ct)
    {
        var term = q?.Trim() ?? string.Empty;
        var size = limit ?? DefaultLimit;
        var errors = new Dictionary<string, string[]>();
        if (term.Length < MinLength || term.Length > MaxLength) { errors["q"] = ["length_2_100"]; }
        if (size is < 1 or > MaxLimit) { errors["limit"] = ["range_1_10"]; }
        if (errors.Count > 0)
        {
            return Result.Failure<AdminSearchDto>(ProjectErrors.Invalid(errors));
        }

        // B5: a term typed from the start of a reference ("PRJ-...") is a prefix search (index range scan); anything else is "contains" (trigram).
        // References are stored upper-case. The branch is outside the lambdas so the SQL keeps a plain LIKE / ILIKE.
        var prefixSearch = term.StartsWith("PRJ-", StringComparison.OrdinalIgnoreCase);
        var pattern = prefixSearch ? Escape(term.ToUpperInvariant()) + "%" : "%" + Escape(term) + "%";
        var normalized = "%" + Escape(SearchText.Normalize(term)) + "%";

        var projectQuery = db.Set<Project>().AsNoTracking().Where(p => p.Status != ProjectStatuses.Draft);
        projectQuery = prefixSearch
            ? projectQuery.Where(p => EF.Functions.Like(p.Reference, pattern) || EF.Functions.ILike(EF.Property<string>(p, "title_search"), normalized))
            : projectQuery.Where(p => EF.Functions.ILike(p.Reference, pattern) || EF.Functions.ILike(EF.Property<string>(p, "title_search"), normalized));
        var projects = await projectQuery
            .OrderBy(p => p.Reference).Take(size)
            .Select(p => new SearchProjectHit(p.Id, p.Reference, p.Title, p.Status)).ToListAsync(ct);

        // a service reference starts with its project reference, so one trigram index covers both kinds of reference
        var serviceQuery = db.Set<ProjectServiceItem>().AsNoTracking().Where(s => s.Status != ServiceStatuses.Draft);
        serviceQuery = prefixSearch
            ? serviceQuery.Where(s => EF.Functions.Like(s.Reference, pattern))
            : serviceQuery.Where(s => EF.Functions.ILike(s.Reference, pattern));
        var services = await serviceQuery
            .OrderBy(s => s.Reference)
            .Select(s => new { s.Id, s.Reference, s.ProjectId, s.Status }).Take(size).ToListAsync(ct);
        var projectRefs = services.Count == 0
            ? []
            : await db.Set<Project>().AsNoTracking().Where(p => services.Select(x => x.ProjectId).Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Reference, ct);
        var serviceHits = services.Select(s => new SearchServiceHit(s.Id, s.Reference, s.ProjectId, projectRefs.GetValueOrDefault(s.ProjectId, string.Empty), s.Status)).ToList();

        // email: exact or prefix on the unique NormalizedEmail index (no leading %), admin only
        var emailPrefix = Escape(term.ToUpperInvariant()) + "%";
        var clients = await PeopleAsync("CLIENT", normalized, emailPrefix, size, ct);
        var freelancers = await PeopleAsync("FREELANCER", normalized, emailPrefix, size, ct);
        return Result.Success(new AdminSearchDto(term, projects, serviceHits, clients, freelancers));
    }

    private async Task<IReadOnlyList<SearchPersonHit>> PeopleAsync(string role, string normalizedPattern, string? emailPrefix, int size, CancellationToken ct)
    {
        var byName = await (from u in db.Set<AppUser>().AsNoTracking()
                            where EF.Functions.ILike(EF.Property<string>(u, "FullNameSearch"), normalizedPattern)
                                  && db.Set<RoleGrant>().Any(g => g.UserId == u.Id && g.Role == role && g.RevokedAt == null)
                            orderby u.FullName
                            select new SearchPersonHit(u.Id, u.FullName, u.Status)).Take(size).ToListAsync(ct);
        if (emailPrefix is null || byName.Count >= size)
        {
            return byName;
        }

        var byEmail = await (from u in db.Set<AppUser>().AsNoTracking()
                             where u.NormalizedEmail != null && EF.Functions.Like(u.NormalizedEmail, emailPrefix)
                                   && db.Set<RoleGrant>().Any(g => g.UserId == u.Id && g.Role == role && g.RevokedAt == null)
                             orderby u.NormalizedEmail
                             select new SearchPersonHit(u.Id, u.FullName, u.Status)).Take(size).ToListAsync(ct);
        return byName.Concat(byEmail.Where(e => byName.All(n => n.Id != e.Id))).Take(size).ToList();
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
