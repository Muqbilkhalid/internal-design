using Microsoft.EntityFrameworkCore;
using Npgsql;
using Platform.Modules.Catalog.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Catalog.Application;

/// <summary>Lookup lists (FR-21): property types, design styles, space types, cities. Route names follow the API contract.</summary>
public sealed class LookupService(AppDbContext db, IAuditLog audit)
{
    public const int MaxPageSize = 100;

    /// <summary>Route segment to audit entity type.</summary>
    private static readonly Dictionary<string, string> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["property-types"] = AuditEntityTypes.PropertyType,
        ["styles"] = AuditEntityTypes.DesignStyle,
        ["space-types"] = AuditEntityTypes.SpaceType,
        ["cities"] = AuditEntityTypes.City,
    };

    public static bool IsKnown(string type) => Kinds.ContainsKey(type);

    private static LookupDto ToDto(LookupItem i) => new(i.Id, i.Code, i.NameAr, i.NameEn, i.IsActive, i.DisplayOrder);

    private static object Snapshot(LookupItem i) => new { i.Code, i.NameAr, i.NameEn, i.IsActive, i.DisplayOrder };

    private IQueryable<LookupItem> Items(string type) => type.ToLowerInvariant() switch
    {
        "property-types" => db.Set<PropertyType>(),
        "styles" => db.Set<DesignStyle>(),
        "space-types" => db.Set<SpaceType>(),
        _ => db.Set<City>(),
    };

    private LookupItem New(string type) => type.ToLowerInvariant() switch
    {
        "property-types" => Add(new PropertyType()),
        "styles" => Add(new DesignStyle()),
        "space-types" => Add(new SpaceType()),
        _ => Add(new City()),
    };

    private T Add<T>(T item) where T : LookupItem
    {
        item.Id = Guid.CreateVersion7();
        db.Add(item);
        return item;
    }

    /// <summary>Active values for forms (anonymous read).</summary>
    public async Task<Result<IReadOnlyList<PublicLookupDto>>> ListActiveAsync(string type, CancellationToken ct)
    {
        if (!IsKnown(type))
        {
            return Result.Failure<IReadOnlyList<PublicLookupDto>>(CatalogErrors.NotFound);
        }

        var rows = await Items(type).AsNoTracking().Where(i => i.IsActive).OrderBy(i => i.DisplayOrder).ThenBy(i => i.Code).ToListAsync(ct);
        return Result.Success<IReadOnlyList<PublicLookupDto>>(rows.Select(i => new PublicLookupDto(i.Id, i.Code, i.NameAr, i.NameEn, i.DisplayOrder)).ToList());
    }

    public async Task<Result<PagedResult<LookupDto>>> ListAsync(string type, bool? active, int page, int pageSize, CancellationToken ct)
    {
        if (!IsKnown(type))
        {
            return Result.Failure<PagedResult<LookupDto>>(CatalogErrors.NotFound);
        }

        var errors = new Dictionary<string, string[]>();
        if (page < 1) { errors["page"] = ["min_1"]; }
        if (pageSize is < 1 or > MaxPageSize) { errors["pageSize"] = ["range_1_100"]; }
        if (errors.Count > 0)
        {
            return Result.Failure<PagedResult<LookupDto>>(CatalogErrors.Invalid(errors));
        }

        var query = Items(type).AsNoTracking();
        if (active is { } a) { query = query.Where(i => i.IsActive == a); }
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(i => i.DisplayOrder).ThenBy(i => i.Code).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return Result.Success(new PagedResult<LookupDto>(rows.Select(ToDto).ToList(), page, pageSize, total));
    }

    public async Task<Result<LookupDto>> GetAsync(string type, Guid id, CancellationToken ct)
    {
        if (!IsKnown(type))
        {
            return Result.Failure<LookupDto>(CatalogErrors.NotFound);
        }

        var item = await Items(type).AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        return item is null ? Result.Failure<LookupDto>(CatalogErrors.NotFound) : Result.Success(ToDto(item));
    }

    public async Task<Result<LookupDto>> CreateAsync(CurrentUser actor, string type, LookupRequest? request, CancellationToken ct)
    {
        if (!IsKnown(type))
        {
            return Result.Failure<LookupDto>(CatalogErrors.NotFound);
        }

        var (values, errors) = CatalogValidator.Lookup(request, codeRequired: true);
        if (values is null)
        {
            return Result.Failure<LookupDto>(CatalogErrors.Invalid(errors));
        }

        var all = await Items(type).AsNoTracking().ToListAsync(ct);
        if (all.Any(i => i.Code == values.Code))
        {
            return Result.Failure<LookupDto>(CatalogErrors.CodeExists);
        }

        if (NameTaken(all, values, null))
        {
            return Result.Failure<LookupDto>(CatalogErrors.NameExists);
        }

        var item = New(type);
        item.Code = values.Code!;
        item.NameAr = values.NameAr;
        item.NameEn = values.NameEn;
        item.DisplayOrder = values.DisplayOrder;
        item.IsActive = true;
        audit.Record(actor, new AuditEntry(Kinds[type] + "_CREATED", Kinds[type], item.Id, After: Snapshot(item)));
        return await SaveAsync(item, ct);
    }

    public async Task<Result<LookupDto>> UpdateAsync(CurrentUser actor, string type, Guid id, LookupRequest? request, CancellationToken ct)
    {
        if (!IsKnown(type))
        {
            return Result.Failure<LookupDto>(CatalogErrors.NotFound);
        }

        var (values, errors) = CatalogValidator.Lookup(request, codeRequired: false);
        if (values is null)
        {
            return Result.Failure<LookupDto>(CatalogErrors.Invalid(errors));
        }

        var all = await Items(type).ToListAsync(ct);
        var item = all.FirstOrDefault(i => i.Id == id);
        if (item is null)
        {
            return Result.Failure<LookupDto>(CatalogErrors.NotFound);
        }

        if (values.Code is not null && values.Code != item.Code)
        {
            return Result.Failure<LookupDto>(CatalogErrors.LookupCodeLocked);
        }

        if (NameTaken(all, values, id))
        {
            return Result.Failure<LookupDto>(CatalogErrors.NameExists);
        }

        var before = Snapshot(item);
        item.NameAr = values.NameAr;
        item.NameEn = values.NameEn;
        item.DisplayOrder = values.DisplayOrder;
        audit.Record(actor, new AuditEntry(Kinds[type] + "_UPDATED", Kinds[type], id, before, Snapshot(item)));
        return await SaveAsync(item, ct);
    }

    public Task<Result<LookupDto>> DeactivateAsync(CurrentUser actor, string type, Guid id, CancellationToken ct) => SetActiveAsync(actor, type, id, false, ct);

    public Task<Result<LookupDto>> ReactivateAsync(CurrentUser actor, string type, Guid id, CancellationToken ct) => SetActiveAsync(actor, type, id, true, ct);

    private async Task<Result<LookupDto>> SetActiveAsync(CurrentUser actor, string type, Guid id, bool active, CancellationToken ct)
    {
        if (!IsKnown(type))
        {
            return Result.Failure<LookupDto>(CatalogErrors.NotFound);
        }

        var item = await Items(type).FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null)
        {
            return Result.Failure<LookupDto>(CatalogErrors.NotFound);
        }

        if (item.IsActive != active)
        {
            var before = Snapshot(item);
            item.IsActive = active;
            audit.Record(actor, new AuditEntry(Kinds[type] + (active ? "_REACTIVATED" : "_DEACTIVATED"), Kinds[type], id, before, Snapshot(item)));
            return await SaveAsync(item, ct);
        }

        return Result.Success(ToDto(item));
    }

    private static bool NameTaken(IEnumerable<LookupItem> all, LookupValues values, Guid? exceptId)
    {
        var ar = SearchText.Normalize(values.NameAr);
        return all.Any(i => i.Id != exceptId
            && (SearchText.Normalize(i.NameAr) == ar || string.Equals(i.NameEn, values.NameEn, StringComparison.OrdinalIgnoreCase)));
    }

    private async Task<Result<LookupDto>> SaveAsync(LookupItem item, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            db.ChangeTracker.Clear();
            return Result.Failure<LookupDto>(pg.ConstraintName?.EndsWith("__code", StringComparison.Ordinal) == true ? CatalogErrors.CodeExists : CatalogErrors.NameExists);
        }

        return Result.Success(ToDto(item));
    }
}
