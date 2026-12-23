using Platform.Modules.Projects.Domain;
using Platform.SharedKernel;

namespace Platform.Modules.Projects.Application;

/// <summary>Space entry of a project (FR-22b).</summary>
public sealed record SpaceRequest(Guid SpaceTypeId, int Count = 1, decimal? AreaM2 = null, string? Notes = null);

/// <summary>
/// Body of <c>POST /projects</c> and <c>PUT /projects/{id}</c>. A draft only needs <c>title</c>; the other fields of
/// FR-22 are optional until submission (FR-23: title, property type, city, total area, requirements, one service).
/// <c>PUT</c> replaces every field and the space and style lists.
/// </summary>
public sealed record ProjectRequest(
    string? Title,
    Guid? PropertyTypeId = null,
    Guid? CityId = null,
    string? District = null,
    string? AddressText = null,
    decimal? LocationLat = null,
    decimal? LocationLng = null,
    decimal? TotalAreaM2 = null,
    int? Floors = null,
    string? Requirements = null,
    string? StyleNotes = null,
    string? ProductNotes = null,
    decimal? BudgetFromSar = null,
    decimal? BudgetToSar = null,
    DateOnly? ExpectedCompletionDate = null,
    IReadOnlyList<SpaceRequest>? Spaces = null,
    IReadOnlyList<Guid>? StyleIds = null);

/// <summary>Body of <c>POST /projects/{id}/services</c> (architecture 11.5.2 G8).</summary>
public sealed record AddServiceRequest(
    Guid CatalogServiceId,
    string? Note = null,
    Guid? LinkedDesignServiceId = null,
    IReadOnlyList<Guid>? AttachedDesignFileIds = null);

/// <summary>Body of <c>PUT /projects/{id}/services/{sid}</c>: the note (FR-34) and the design link of a service that is not assigned yet.</summary>
public sealed record UpdateServiceRequest(string? Note = null, Guid? LinkedDesignServiceId = null);

/// <summary>Body of <c>POST /projects/{id}/references</c>: a file (<c>fileId</c>) or a link (<c>url</c>, https), optionally the client's own design of a service (<c>serviceId</c>).</summary>
public sealed record AddReferenceRequest(Guid? FileId = null, string? Url = null, string? Title = null, string? Note = null, Guid? ServiceId = null);

public sealed record CatalogServiceRefDto(Guid Id, string Code, string NameAr, string NameEn, string Type);

public sealed record FreelancerRefDto(Guid Id, string? DisplayName);

/// <summary><c>ServiceSummaryDto</c> of architecture 11.5.2 (G1). <c>Version</c> is the row version for the action bodies of t2.</summary>
public sealed record ServiceSummaryDto(
    Guid Id,
    string Reference,
    Guid ProjectId,
    string ProjectReference,
    string ProjectTitle,
    Guid? CityId,
    CatalogServiceRefDto CatalogService,
    string Status,
    bool IsHandoverOffer,
    Guid? LinkedDesignServiceId,
    FreelancerRefDto? CurrentFreelancer,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset UpdatedAt,
    bool NeedsMyAction,
    IReadOnlyList<string> AllowedActions,
    string? Note,
    int RevisionsUsed,
    int RevisionsAllowed,
    string Version,
    DateTimeOffset? OfferSentAt = null,
    bool ReminderDue = false,
    bool Rated = false);

/// <summary>Who is asking, for the audience-shaped views: role CLIENT, FREELANCER or ADMIN and the user id.</summary>
public sealed record ServiceViewer(string Role, Guid UserId)
{
    public static readonly ServiceViewer Client = new(Platform.Modules.Workflow.Domain.StatusActor.ClientRole, Guid.Empty);

    public static ServiceViewer From(CurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new ServiceViewer(
            user.IsInRole(Roles.Admin) ? Platform.Modules.Workflow.Domain.StatusActor.AdminRole
            : user.IsInRole(Roles.Freelancer) ? Platform.Modules.Workflow.Domain.StatusActor.FreelancerRole
            : Platform.Modules.Workflow.Domain.StatusActor.ClientRole,
            user.Id);
    }
}

/// <summary>Filters of <c>GET /services</c> and <c>GET /admin/queue</c>. <c>Status</c> accepts several values (repeated or comma separated).</summary>
public sealed record ServiceListQuery(
    IReadOnlyList<string>? Status = null,
    Guid? ProjectId = null,
    string? CatalogServiceType = null,
    Guid? CatalogServiceId = null,
    Guid? CityId = null,
    bool? IsHandoverOffer = null,
    bool? ReminderDue = null,
    Guid? FreelancerId = null,
    bool? Past = null,
    bool? Unrated = null,
    bool? RevisionLimit = null,
    DateTimeOffset? UpdatedFrom = null,
    DateTimeOffset? UpdatedTo = null,
    string? Q = null,
    string? Sort = null,
    int Page = 1,
    int PageSize = 20);

public sealed record ReferenceDto(Guid Id, string Purpose, Guid? ServiceId, string Kind, Guid? FileId, string? FileName, string? Url, string? Title, string? Note);

public sealed record SpaceDto(Guid Id, Guid SpaceTypeId, int Count, decimal? AreaM2, string? Notes);

public sealed record ProjectSummaryDto(
    Guid Id,
    string Reference,
    string Title,
    string Status,
    Guid? CityId,
    string? CityNameAr,
    string? CityNameEn,
    int ServiceCount,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int UnreadMessages = 0,
    DateTimeOffset? LastMessageAt = null,
    string? LastMessagePreview = null);

/// <summary>Filters of <c>GET /projects</c> (FR-65). Service filters match when the project holds one service meeting all of them. <c>FreelancerId</c> is admin only (400 for others).</summary>
public sealed record ProjectListQuery(
    string? Status = null,
    IReadOnlyList<string>? ServiceStatus = null,
    string? Type = null,
    Guid? CatalogServiceId = null,
    Guid? CityId = null,
    Guid? FreelancerId = null,
    bool? Past = null,
    DateTimeOffset? CreatedFrom = null,
    DateTimeOffset? CreatedTo = null,
    DateTimeOffset? UpdatedFrom = null,
    DateTimeOffset? UpdatedTo = null,
    bool? HasUnread = null,
    string? Q = null,
    string? Sort = null,
    int Page = 1,
    int PageSize = 20);

/// <summary>Chat fields of one project for the caller (contract G2). <c>Preview</c> is empty when the last message is hidden.</summary>
public sealed record ProjectChatInfo(int Unread, DateTimeOffset? LastMessageAt, string Preview);

/// <summary>Implemented by the Chat module (it depends on Projects, not the reverse): the G2 fields in one batch query, the unread filter and the unread total.</summary>
public interface IProjectChatInfoProvider
{
    Task<IReadOnlyDictionary<Guid, ProjectChatInfo>> GetAsync(CurrentUser user, IReadOnlyCollection<Guid> projectIds, CancellationToken ct);

    /// <summary>Projects whose chat has messages the caller has not read (not their own, not hidden), under the access rules of <c>GET /chats/unread</c>.</summary>
    Task<IReadOnlyCollection<Guid>> UnreadProjectIdsAsync(CurrentUser user, CancellationToken ct);

    Task<int> UnreadTotalAsync(CurrentUser user, CancellationToken ct);
}

public sealed record ProjectDetailDto(
    Guid Id,
    string Reference,
    string Title,
    string Status,
    Guid? PropertyTypeId,
    Guid? CityId,
    string? CityNameAr,
    string? CityNameEn,
    string? District,
    string? AddressText,
    decimal? LocationLat,
    decimal? LocationLng,
    decimal? TotalAreaM2,
    int? Floors,
    string? Requirements,
    string? StyleNotes,
    string? ProductNotes,
    decimal? BudgetFromSar,
    decimal? BudgetToSar,
    DateOnly? ExpectedCompletionDate,
    IReadOnlyList<SpaceDto> Spaces,
    IReadOnlyList<Guid> StyleIds,
    IReadOnlyList<ServiceSummaryDto> Services,
    IReadOnlyList<ReferenceDto> References,
    bool CanEdit,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Version);

/// <summary>Result of an operation plus the HTTP status to use (201 for creations).</summary>
public sealed record CreatedOrOk<T>(T Value, bool Created);

/// <summary>
/// Pure validation of the project body (FR-22, FR-23). Field names in the error map are the JSON names (camelCase).
/// Returns the trimmed values and the errors; it never touches the database (lookup existence is checked by the service).
/// </summary>
public static class ProjectValidator
{
    public const int TitleMax = 150;
    public const int RequirementsMax = 5000;
    public const int StyleNotesMax = 1000;
    public const int ProductNotesMax = 2000;
    public const int MaxSpaces = 50;
    public const int MaxStyles = 20;

    /// <summary>The date in Saudi Arabia (UTC+3, no daylight saving), used for "expected completion date must be in the future".</summary>
    public static DateOnly TodayInKsa(DateTimeOffset now) => DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(3)).DateTime);

    /// <summary>
    /// <paramref name="requireSubmitFields"/> is true when the project is (or becomes) ACTIVE: property type, city, total area
    /// and requirements are mandatory (FR-23, constraint ck_projects__submitted_required).
    /// </summary>
    public static Dictionary<string, string[]> Validate(ProjectRequest? request, DateOnly today, bool requireSubmitFields)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            errors["body"] = ["required"];
            return errors;
        }

        Text(errors, "title", request.Title, TitleMax, required: true);
        Text(errors, "district", request.District, 100);
        Text(errors, "addressText", request.AddressText, 500);
        Text(errors, "requirements", request.Requirements, RequirementsMax, required: requireSubmitFields);
        Text(errors, "styleNotes", request.StyleNotes, StyleNotesMax);
        Text(errors, "productNotes", request.ProductNotes, ProductNotesMax);

        if (requireSubmitFields)
        {
            Require(errors, "propertyTypeId", request.PropertyTypeId is not null);
            Require(errors, "cityId", request.CityId is not null);
            Require(errors, "totalAreaM2", request.TotalAreaM2 is not null);
        }

        if (request.TotalAreaM2 is { } area && (area <= 0 || area >= 100_000_000m))
        {
            errors["totalAreaM2"] = ["range"];
        }

        if (request.Floors is { } floors && floors is < 1 or > 200)
        {
            errors["floors"] = ["range_1_200"];
        }

        if (request.LocationLat is { } lat && lat is < -90 or > 90)
        {
            errors["locationLat"] = ["range"];
        }

        if (request.LocationLng is { } lng && lng is < -180 or > 180)
        {
            errors["locationLng"] = ["range"];
        }

        if ((request.LocationLat is null) != (request.LocationLng is null))
        {
            errors["locationLat"] = ["pin_needs_both"];
        }

        if (request.BudgetFromSar is < 0)
        {
            errors["budgetFromSar"] = ["min_0"];
        }

        if (request.BudgetToSar is < 0)
        {
            errors["budgetToSar"] = ["min_0"];
        }

        if (request.BudgetFromSar is { } from && request.BudgetToSar is { } to && from > to)
        {
            errors["budgetToSar"] = ["below_from"];
        }

        if (request.ExpectedCompletionDate is { } date && date <= today)
        {
            errors["expectedCompletionDate"] = ["must_be_future"];
        }

        if (request.Spaces is { } spaces)
        {
            if (spaces.Count > MaxSpaces)
            {
                errors["spaces"] = ["too_many"];
            }

            for (var i = 0; i < spaces.Count; i++)
            {
                var space = spaces[i];
                if (space is null || space.SpaceTypeId == Guid.Empty)
                {
                    errors[$"spaces[{i}].spaceTypeId"] = ["required"];
                    continue;
                }

                if (space.Count is < 1 or > 100)
                {
                    errors[$"spaces[{i}].count"] = ["range_1_100"];
                }

                if (space.AreaM2 is <= 0 or >= 1_000_000m)
                {
                    errors[$"spaces[{i}].areaM2"] = ["range"];
                }

                if (space.Notes is { Length: > 500 })
                {
                    errors[$"spaces[{i}].notes"] = ["max_500"];
                }
            }
        }

        if (request.StyleIds is { Count: > MaxStyles })
        {
            errors["styleIds"] = ["too_many"];
        }

        return errors;
    }

    /// <summary>Trims and turns empty text into null.</summary>
    public static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>Validates a reference body: exactly one of file or https link.</summary>
    public static Dictionary<string, string[]> ValidateReference(AddReferenceRequest? request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            errors["body"] = ["required"];
            return errors;
        }

        var hasFile = request.FileId is not null && request.FileId != Guid.Empty;
        var hasUrl = !string.IsNullOrWhiteSpace(request.Url);
        if (hasFile == hasUrl)
        {
            errors["fileId"] = ["file_or_url"];
        }

        if (hasUrl)
        {
            var url = request.Url!.Trim();
            if (url.Length > 2048 || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                errors["url"] = ["https_url"];
            }
        }

        Text(errors, "title", request.Title, 200);
        Text(errors, "note", request.Note, 1000);
        return errors;
    }

    private static void Text(Dictionary<string, string[]> errors, string field, string? value, int max, bool required = false)
    {
        var clean = Clean(value);
        if (clean is null)
        {
            if (required)
            {
                errors[field] = ["required"];
            }

            return;
        }

        if (clean.Length > max)
        {
            errors[field] = [$"max_{max}"];
        }
    }

    private static void Require(Dictionary<string, string[]> errors, string field, bool present)
    {
        if (!present)
        {
            errors[field] = ["required"];
        }
    }
}
