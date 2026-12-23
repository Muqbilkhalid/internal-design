using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Audit;

/// <summary>Entry point of the Audit module: its assembly carries the entity configuration.</summary>
public static class AuditModule
{
    public static Assembly Assembly => typeof(AuditModule).Assembly;

    /// <summary>Registers <see cref="IAuditLog"/> (same-transaction writer) and the read service.</summary>
    public static IServiceCollection AddAuditModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddScoped<IAuditLog, AuditLogWriter>();
        services.AddScoped<AuditQueryService>();
        return services;
    }
}

/// <summary>Table <c>audit_log</c> (append-only; triggers forbid UPDATE / DELETE).</summary>
public sealed class AuditLogRow
{
    public Guid Id { get; set; }

    public long Seq { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public string ActorType { get; set; } = "USER";

    public Guid? ActorUserId { get; set; }

    public string? ActorRole { get; set; }

    public string Action { get; set; } = string.Empty;

    public string EntityType { get; set; } = string.Empty;

    public Guid EntityId { get; set; }

    public Guid? ProjectId { get; set; }

    public string? Reason { get; set; }

    public string? OldValues { get; set; }

    public string? NewValues { get; set; }

    public string? CorrelationId { get; set; }
}

internal sealed class AuditLogRowConfiguration : IEntityTypeConfiguration<AuditLogRow>
{
    public void Configure(EntityTypeBuilder<AuditLogRow> builder)
    {
        builder.ToTable("audit_log", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Seq).ValueGeneratedOnAdd().Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Property(x => x.Seq).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Property(x => x.OldValues).HasColumnType("jsonb");
        builder.Property(x => x.NewValues).HasColumnType("jsonb");
    }
}

internal sealed class AuditLogWriter(AppDbContext db, TimeProvider clock, IHttpContextAccessor http) : IAuditLog
{
    public void Record(CurrentUser actor, AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(entry);
        var correlation = System.Diagnostics.Activity.Current?.Id ?? http.HttpContext?.TraceIdentifier;
        db.Add(new AuditLogRow
        {
            Id = Guid.CreateVersion7(),
            OccurredAt = clock.GetUtcNow(),
            ActorType = "USER",
            ActorUserId = actor.Id,
            ActorRole = actor.IsInRole(Roles.Admin) ? "ADMIN" : actor.IsInRole(Roles.Freelancer) ? "FREELANCER" : "CLIENT",
            Action = entry.Action,
            EntityType = entry.EntityType,
            EntityId = entry.EntityId,
            ProjectId = entry.ProjectId,
            Reason = entry.Reason,
            OldValues = AuditJson.Serialize(entry.Before),
            NewValues = AuditJson.Serialize(entry.After),
            CorrelationId = correlation is { Length: > 64 } ? correlation[..64] : correlation,
        });
    }
}

public sealed record AuditLogItem(
    Guid Id, long Seq, DateTimeOffset OccurredAt, string ActorType, Guid? ActorUserId, string? ActorRole, string Action,
    string EntityType, Guid EntityId, Guid? ProjectId, string? Reason, System.Text.Json.JsonElement? Before, System.Text.Json.JsonElement? After);

/// <summary>Filters of <c>GET /admin/audit-log</c>.</summary>
public sealed record AuditQuery(string? EntityType, Guid? EntityId, Guid? ActorId, string? Action, DateTimeOffset? From, DateTimeOffset? To, int Page, int PageSize);

public sealed class AuditQueryService(AppDbContext db)
{
    public const int MaxPageSize = 100;

    public async Task<Result<PagedResult<AuditLogItem>>> ListAsync(AuditQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var errors = new Dictionary<string, string[]>();
        if (query.Page < 1)
        {
            errors["page"] = ["min_1"];
        }

        if (query.PageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = ["range_1_100"];
        }

        if (query.EntityType is not null && !AuditEntityTypes.All.Contains(query.EntityType))
        {
            errors["entityType"] = ["invalid"];
        }

        if (query.From is { } from && query.To is { } to && from > to)
        {
            errors["from"] = ["after_to"];
        }

        if (errors.Count > 0)
        {
            return Result.Failure<PagedResult<AuditLogItem>>(new Error("validation_failed", "One or more filters are invalid.", errors));
        }

        var rows = db.Set<AuditLogRow>().AsNoTracking().AsQueryable();
        if (query.EntityType is not null) { rows = rows.Where(r => r.EntityType == query.EntityType); }
        if (query.EntityId is { } entityId) { rows = rows.Where(r => r.EntityId == entityId); }
        if (query.ActorId is { } actorId) { rows = rows.Where(r => r.ActorUserId == actorId); }
        if (!string.IsNullOrWhiteSpace(query.Action)) { var action = query.Action.Trim().ToUpperInvariant(); rows = rows.Where(r => r.Action == action); }
        if (query.From is { } f) { rows = rows.Where(r => r.OccurredAt >= f); }
        if (query.To is { } t) { rows = rows.Where(r => r.OccurredAt <= t); }

        var total = await rows.CountAsync(ct);
        var page = await rows.OrderByDescending(r => r.Seq).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);
        var items = page.Select(r => new AuditLogItem(
            r.Id, r.Seq, r.OccurredAt, r.ActorType, r.ActorUserId, r.ActorRole, r.Action, r.EntityType, r.EntityId, r.ProjectId, r.Reason,
            Parse(r.OldValues), Parse(r.NewValues))).ToList();
        return Result.Success(new PagedResult<AuditLogItem>(items, query.Page, query.PageSize, total));
    }

    private static System.Text.Json.JsonElement? Parse(string? json)
        => json is null ? null : System.Text.Json.JsonDocument.Parse(json).RootElement.Clone();
}
