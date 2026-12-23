using Platform.Modules.Workflow.Domain;
using Platform.SharedKernel;

namespace Platform.Modules.Projects.Domain;

/// <summary>Table <c>projects</c>: a client's property job (FR-22). It holds one or more services.</summary>
public sealed class Project
{
    public Guid Id { get; set; }

    /// <summary>PRJ-2026-000123 (FR-25).</summary>
    public string Reference { get; set; } = string.Empty;

    public Guid ClientId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Status { get; set; } = ProjectStatuses.Draft;

    public Guid? PropertyTypeId { get; set; }

    public Guid? CityId { get; set; }

    public string? District { get; set; }

    public string? AddressText { get; set; }

    public decimal? LocationLat { get; set; }

    public decimal? LocationLng { get; set; }

    public decimal? TotalAreaM2 { get; set; }

    public short? Floors { get; set; }

    public string? Requirements { get; set; }

    public string? StyleNotes { get; set; }

    public string? ProductNotes { get; set; }

    public decimal? BudgetFromSar { get; set; }

    public decimal? BudgetToSar { get; set; }

    public DateOnly? ExpectedCompletionDate { get; set; }

    /// <summary>Last used service number; the next service gets this plus one (reference suffix -S02).</summary>
    public short LastServiceNo { get; set; }

    public DateTimeOffset? SubmittedAt { get; set; }

    /// <summary>Set when the first service reaches IN_PROGRESS; after that the client can no longer edit (FR-26).</summary>
    public DateTimeOffset? WorkStartedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Table <c>project_spaces</c>.</summary>
public sealed class ProjectSpace
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public Guid SpaceTypeId { get; set; }

    public short Count { get; set; } = 1;

    public decimal? AreaM2 { get; set; }

    public string? Notes { get; set; }

    public short SortOrder { get; set; }
}

/// <summary>Table <c>project_styles</c> (composite key).</summary>
public sealed class ProjectStyle
{
    public Guid ProjectId { get; set; }

    public Guid DesignStyleId { get; set; }
}

/// <summary>
/// Table <c>project_references</c>: a reference file or link (purpose GENERAL), or a design the client already has for an
/// implementation service (purpose CLIENT_DESIGN, with <see cref="ProjectServiceId"/>).
/// </summary>
public sealed class ProjectReference
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public string Purpose { get; set; } = ReferencePurposes.General;

    public Guid? ProjectServiceId { get; set; }

    /// <summary>FILE or LINK.</summary>
    public string Kind { get; set; } = ReferenceKinds.Link;

    public Guid? FileId { get; set; }

    public string? Url { get; set; }

    public string? Title { get; set; }

    public string? Note { get; set; }

    public short SortOrder { get; set; }
}

/// <summary>Table <c>idempotency_keys</c>: the stored answer of a POST that carried an <c>Idempotency-Key</c> (24 h).</summary>
public sealed class IdempotencyRecord
{
    public Guid UserId { get; set; }

    public string IdempotencyKey { get; set; } = string.Empty;

    public string Operation { get; set; } = string.Empty;

    public byte[] RequestHash { get; set; } = [];

    public int ResponseStatus { get; set; }

    public string? ResponseBody { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Read-only view of <c>conversations</c> (owned by the Chat module): the last message time of a project, used by <c>GET /projects?sort=-lastMessageAt</c> (G2).</summary>
public sealed class ProjectChatActivity
{
    public Guid ProjectId { get; set; }

    public DateTimeOffset? LastMessageAt { get; set; }
}

public static class ProjectStatuses
{
    public const string Draft = "DRAFT";
    public const string Active = "ACTIVE";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Draft, Active, Completed, Cancelled };
}

public static class ReferencePurposes
{
    public const string General = "GENERAL";
    public const string ClientDesign = "CLIENT_DESIGN";
}

public static class ReferenceKinds
{
    public const string File = "FILE";
    public const string Link = "LINK";
}

/// <summary>Stable error codes of the project endpoints (architecture 11.5.4 and 11.6).</summary>
public static class ProjectErrors
{
    public static readonly Error NotFound = new("not_found", "The project does not exist or is not yours.");
    public static readonly Error NotDraft = new("project_not_draft", "Only a draft project can be deleted or submitted.");
    public static readonly Error EditLocked = new("project_edit_locked", "Work has started on this project; ask for changes in the chat (FR-26).");
    public static readonly Error Closed = new("project_closed", "The project is completed or cancelled.");
    public static readonly Error ServiceNotFound = new("not_found", "The service does not exist in this project.");
    public static readonly Error ServiceNotDraft = new("service_not_draft", "Only a service that has not been submitted can be removed.");
    public static readonly Error ServiceNotEditable = new("service_not_editable", "The service can no longer be changed by the client.");
    public static readonly Error ServiceAlreadyRequested = new("service_already_requested", "This service is already in the project.");
    public static readonly Error DesignLinkInvalid = new("design_link_invalid", "The linked service must be a design service of the same project that is not cancelled.");
    public static readonly Error CatalogServiceInvalid = new("catalog_service_invalid", "The catalog service does not exist or is not active.");
    public static readonly Error StatusChanged = new("status_changed", "The project was changed by someone else. Reload and try again.");
    public static readonly Error ReferenceNotFound = new("not_found", "The reference does not exist in this project.");
    public static readonly Error IdempotencyKeyReused = new("idempotency_key_reused", "This Idempotency-Key was already used with a different request.");

    public static Error Invalid(IReadOnlyDictionary<string, string[]> errors) => new("validation_failed", "One or more fields are invalid.", errors);
}

/// <summary>Business rules that need no database (unit-tested).</summary>
public static class ProjectRules
{
    /// <summary>Edit rule (FR-24, FR-26): a draft, or an active project until work starts. Null means editable.</summary>
    public static Error? CheckEditable(string status, DateTimeOffset? workStartedAt) => status switch
    {
        ProjectStatuses.Draft => null,
        ProjectStatuses.Active => workStartedAt is null ? null : ProjectErrors.EditLocked,
        _ => ProjectErrors.Closed,
    };

    /// <summary>A service can be added while the project is a draft or active (FR-27); not after it is closed.</summary>
    public static Error? CheckCanAddService(string status) => status is ProjectStatuses.Draft or ProjectStatuses.Active ? null : ProjectErrors.Closed;

    /// <summary>
    /// FR-30 / FR-31: an implementation whose catalog entry says a design is REQUIRED needs a link to a design service or the
    /// client's own design files; OPTIONAL and NONE need nothing.
    /// </summary>
    public static bool DesignInputMissing(string serviceType, string designRequirement, bool hasLink, bool hasOwnDesign)
        => serviceType == "IMPLEMENTATION" && designRequirement == "REQUIRED" && !hasLink && !hasOwnDesign;

    /// <summary>
    /// Project status derived from its services (SRS 4.4, BR-24): DRAFT while every service is DRAFT; ACTIVE while one is not final;
    /// COMPLETED when all are final and one is COMPLETED; CANCELLED when all are CANCELLED. A project without services keeps its status.
    /// </summary>
    public static string DeriveStatus(string current, IReadOnlyCollection<string> serviceStatuses)
    {
        ArgumentNullException.ThrowIfNull(serviceStatuses);
        if (serviceStatuses.Count == 0)
        {
            return current;
        }

        if (serviceStatuses.All(s => s == ServiceStatuses.Draft))
        {
            return ProjectStatuses.Draft;
        }

        if (serviceStatuses.Any(s => !ServiceStatuses.IsFinal(s)))
        {
            return ProjectStatuses.Active;
        }

        return serviceStatuses.Any(s => s == ServiceStatuses.Completed) ? ProjectStatuses.Completed : ProjectStatuses.Cancelled;
    }

    /// <summary>The year part of the reference counter key, e.g. PRJ-2026.</summary>
    public static string CounterKey(DateTimeOffset now) => $"PRJ-{now.UtcDateTime.Year}";

    public static string ProjectReferenceOf(string counterKey, long value) => $"{counterKey}-{value:000000}";

    public static string ServiceReferenceOf(string projectReference, int serviceNo) => $"{projectReference}-S{serviceNo:00}";
}
