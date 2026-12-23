using Microsoft.EntityFrameworkCore;
using Npgsql;
using Platform.Modules.Catalog.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Catalog.Application;

/// <summary>Catalog management (FR-19, FR-20) and the public active list. Every change and its audit row share one SaveChanges.</summary>
public sealed class CatalogAdminService(AppDbContext db, IAuditLog audit)
{
    public const int MaxPageSize = 100;

    internal static string Pascal(string value) => value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..].ToLowerInvariant();

    internal static CatalogServiceDto ToDto(CatalogServiceItem s, bool inUse) => new(
        s.Id, s.Code, s.NameAr, s.NameEn, s.DescriptionAr, s.DescriptionEn, Pascal(s.ServiceType), Pascal(s.DesignRequirement), s.IsActive, s.DisplayOrder, inUse);

    /// <summary>Active services for the client wizard (anonymous read).</summary>
    public async Task<IReadOnlyList<PublicCatalogServiceDto>> ListActiveAsync(CancellationToken ct)
        => (await db.Set<CatalogServiceItem>().AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.DisplayOrder).ThenBy(s => s.Code).ToListAsync(ct))
            .Select(s => new PublicCatalogServiceDto(s.Id, s.Code, s.NameAr, s.NameEn, s.DescriptionAr, s.DescriptionEn, Pascal(s.ServiceType), Pascal(s.DesignRequirement), s.DisplayOrder))
            .ToList();

    public async Task<Result<PagedResult<CatalogServiceDto>>> ListAsync(string? type, bool? active, int page, int pageSize, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var typeValue = type?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(typeValue) && typeValue is not (CatalogValidator.Design or CatalogValidator.Implementation))
        {
            errors["type"] = ["invalid"];
        }

        if (page < 1) { errors["page"] = ["min_1"]; }
        if (pageSize is < 1 or > MaxPageSize) { errors["pageSize"] = ["range_1_100"]; }
        if (errors.Count > 0)
        {
            return Result.Failure<PagedResult<CatalogServiceDto>>(CatalogErrors.Invalid(errors));
        }

        var query = db.Set<CatalogServiceItem>().AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(typeValue)) { query = query.Where(s => s.ServiceType == typeValue); }
        if (active is { } a) { query = query.Where(s => s.IsActive == a); }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(s => s.DisplayOrder).ThenBy(s => s.Code).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var used = await UsedIdsAsync(rows.Select(r => r.Id).ToArray(), ct);
        return Result.Success(new PagedResult<CatalogServiceDto>(rows.Select(r => ToDto(r, used.Contains(r.Id))).ToList(), page, pageSize, total));
    }

    public async Task<Result<CatalogServiceDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var item = await db.Set<CatalogServiceItem>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        return item is null ? Result.Failure<CatalogServiceDto>(CatalogErrors.NotFound) : Result.Success(ToDto(item, await IsUsedAsync(id, ct)));
    }

    public async Task<Result<CatalogServiceDto>> CreateAsync(CurrentUser actor, CatalogServiceRequest? request, CancellationToken ct)
    {
        var (values, errors) = CatalogValidator.Service(request);
        if (values is null)
        {
            return Result.Failure<CatalogServiceDto>(CatalogErrors.Invalid(errors));
        }

        var all = await db.Set<CatalogServiceItem>().AsNoTracking().ToListAsync(ct);
        if (all.Any(s => s.Code == values.Code))
        {
            return Result.Failure<CatalogServiceDto>(CatalogErrors.CodeExists);
        }

        if (NameTaken(all, values.NameAr, null))
        {
            return Result.Failure<CatalogServiceDto>(CatalogErrors.NameExists);
        }

        var item = new CatalogServiceItem
        {
            Id = Guid.CreateVersion7(),
            Code = values.Code,
            NameAr = values.NameAr,
            NameEn = values.NameEn,
            DescriptionAr = values.DescriptionAr,
            DescriptionEn = values.DescriptionEn,
            ServiceType = values.Type,
            DesignRequirement = values.DesignRequirement,
            DisplayOrder = values.DisplayOrder,
            IsActive = true,
        };
        db.Add(item);
        audit.Record(actor, new AuditEntry("CATALOG_SERVICE_CREATED", AuditEntityTypes.CatalogService, item.Id, After: Snapshot(item)));
        return await SaveAsync(item, false, ct);
    }

    public async Task<Result<CatalogServiceDto>> UpdateAsync(CurrentUser actor, Guid id, CatalogServiceRequest? request, CancellationToken ct)
    {
        var (values, errors) = CatalogValidator.Service(request);
        if (values is null)
        {
            return Result.Failure<CatalogServiceDto>(CatalogErrors.Invalid(errors));
        }

        var item = await db.Set<CatalogServiceItem>().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (item is null)
        {
            return Result.Failure<CatalogServiceDto>(CatalogErrors.NotFound);
        }

        // Code never changes (SRS §6.2); the type is locked once a project service uses the item (FR-19). The DB trigger enforces both too.
        var used = await IsUsedAsync(id, ct);
        if (values.Code != item.Code || (used && values.Type != item.ServiceType))
        {
            return Result.Failure<CatalogServiceDto>(CatalogErrors.ServiceLocked);
        }

        var all = await db.Set<CatalogServiceItem>().AsNoTracking().ToListAsync(ct);
        if (NameTaken(all, values.NameAr, id))
        {
            return Result.Failure<CatalogServiceDto>(CatalogErrors.NameExists);
        }

        var before = Snapshot(item);
        item.NameAr = values.NameAr;
        item.NameEn = values.NameEn;
        item.DescriptionAr = values.DescriptionAr;
        item.DescriptionEn = values.DescriptionEn;
        item.ServiceType = values.Type;
        item.DesignRequirement = values.DesignRequirement;
        item.DisplayOrder = values.DisplayOrder;
        audit.Record(actor, new AuditEntry("CATALOG_SERVICE_UPDATED", AuditEntityTypes.CatalogService, id, before, Snapshot(item)));
        return await SaveAsync(item, used, ct);
    }

    /// <summary>FR-20: a stopped service cannot be chosen for new requests; existing requests continue. Idempotent.</summary>
    public Task<Result<CatalogServiceDto>> StopAsync(CurrentUser actor, Guid id, CancellationToken ct) => SetActiveAsync(actor, id, false, ct);

    public Task<Result<CatalogServiceDto>> ReactivateAsync(CurrentUser actor, Guid id, CancellationToken ct) => SetActiveAsync(actor, id, true, ct);

    private async Task<Result<CatalogServiceDto>> SetActiveAsync(CurrentUser actor, Guid id, bool active, CancellationToken ct)
    {
        var item = await db.Set<CatalogServiceItem>().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (item is null)
        {
            return Result.Failure<CatalogServiceDto>(CatalogErrors.NotFound);
        }

        if (item.IsActive != active)
        {
            var before = Snapshot(item);
            item.IsActive = active;
            audit.Record(actor, new AuditEntry(active ? "CATALOG_SERVICE_REACTIVATED" : "CATALOG_SERVICE_STOPPED", AuditEntityTypes.CatalogService, id, before, Snapshot(item)));
            return await SaveAsync(item, null, ct);
        }

        return Result.Success(ToDto(item, await IsUsedAsync(id, ct)));
    }

    private async Task<Result<CatalogServiceDto>> SaveAsync(CatalogServiceItem item, bool? used, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return Result.Failure<CatalogServiceDto>(CatalogErrors.CodeExists);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.CheckViolation } pg
            && (pg.MessageText.Contains("immutable", StringComparison.Ordinal) || pg.MessageText.Contains("cannot change", StringComparison.Ordinal)))
        {
            db.ChangeTracker.Clear();
            return Result.Failure<CatalogServiceDto>(CatalogErrors.ServiceLocked);
        }

        return Result.Success(ToDto(item, used ?? await IsUsedAsync(item.Id, ct)));
    }

    private static bool NameTaken(IEnumerable<CatalogServiceItem> all, string nameAr, Guid? exceptId)
    {
        var normalized = SearchText.Normalize(nameAr);
        return all.Any(s => s.Id != exceptId && SearchText.Normalize(s.NameAr) == normalized);
    }

    private static object Snapshot(CatalogServiceItem s) => new
    {
        s.Code,
        s.NameAr,
        s.NameEn,
        s.DescriptionAr,
        s.DescriptionEn,
        Type = s.ServiceType,
        s.DesignRequirement,
        s.IsActive,
        s.DisplayOrder,
    };

    private async Task<bool> IsUsedAsync(Guid id, CancellationToken ct)
        => await db.Database.SqlQuery<int>($"select 1 as \"Value\" from app.project_services where catalog_service_id = {id} limit 1").AnyAsync(ct);

    private async Task<HashSet<Guid>> UsedIdsAsync(Guid[] ids, CancellationToken ct)
        => (await db.Database.SqlQuery<Guid>($"select distinct catalog_service_id as \"Value\" from app.project_services where catalog_service_id = any({ids})").ToListAsync(ct)).ToHashSet();
}
