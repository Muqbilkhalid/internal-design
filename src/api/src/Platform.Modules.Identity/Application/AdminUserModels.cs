using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

/// <summary>A user in an admin list. <see cref="Status"/> is ACTIVE, DEACTIVATED or INVITED (invitation not accepted yet).</summary>
public sealed record AdminUserItem(
    Guid Id, string FullName, string? Email, string? Mobile, string Status, string PreferredLanguage,
    DateTimeOffset CreatedAt, DateTimeOffset? InvitedAt, DateTimeOffset? LastSignInAt,
    bool IsLocked = false, string? LockReason = null, DateTimeOffset? LockedUntil = null, DateTimeOffset? LockedAt = null);

public sealed record NamedRef(Guid Id, string Code, string NameAr, string NameEn);

/// <summary>Freelancer row of the admin list (FR-17). Rating and workload are admin only.</summary>
public sealed record FreelancerListItem(
    Guid Id, string FullName, string? Email, string? Mobile, string Status, string PreferredLanguage,
    IReadOnlyList<string> WorkRoles, IReadOnlyList<Guid> ServiceIds, IReadOnlyList<Guid> CityIds,
    int OpenWorkload, int PendingOffers, decimal? AverageRating, int RatingsCount, DateTimeOffset CreatedAt, DateTimeOffset? LastSignInAt,
    bool IsLocked = false, string? LockReason = null, DateTimeOffset? LockedUntil = null, DateTimeOffset? LockedAt = null);

public sealed record FreelancerDetail(
    Guid Id, string FullName, string? Email, string? Mobile, string Status, string PreferredLanguage, string? Bio,
    IReadOnlyList<string> WorkRoles, IReadOnlyList<NamedRef> Services, IReadOnlyList<NamedRef> Cities,
    int OpenWorkload, int PendingOffers, decimal? AverageRating, int RatingsCount,
    DateTimeOffset CreatedAt, DateTimeOffset? InvitedAt, DateTimeOffset? LastSignInAt, string? StatusReason,
    bool IsLocked = false, string? LockReason = null, DateTimeOffset? LockedUntil = null, DateTimeOffset? LockedAt = null);

public sealed record ClientDetail(
    Guid Id, string FullName, string? Email, bool EmailConfirmed, string? Mobile, bool MobileConfirmed, string Status, string PreferredLanguage,
    DateTimeOffset CreatedAt, DateTimeOffset? LastSignInAt, string? StatusReason,
    IReadOnlyDictionary<string, int> ProjectCounts, IReadOnlyList<ConsentInfo> Consents,
    bool IsLocked = false, string? LockReason = null, DateTimeOffset? LockedUntil = null, DateTimeOffset? LockedAt = null);

public sealed record ConsentInfo(string DocumentType, string DocumentVersion, DateTimeOffset AcceptedAt);

/// <summary>Create / update body of a freelancer. <c>Email</c> cannot change after creation. <c>WorkRoles</c>: Designer, Implementer.</summary>
public sealed record FreelancerRequest(
    string? FullName, string? Email, string? Mobile, string? PreferredLanguage, string? Bio,
    IReadOnlyList<Guid>? CityIds, IReadOnlyList<string>? WorkRoles, IReadOnlyList<Guid>? ServiceIds);

public sealed record AdminInviteRequest(string? FullName, string? Email, string? Mobile, string? PreferredLanguage);

public sealed record StatusChangeRequest(string? Reason);

public sealed record FreelancerFilter(
    IReadOnlyList<string>? Roles, IReadOnlyList<Guid>? ServiceIds, IReadOnlyList<Guid>? CityIds, string? Status, string? Q,
    int? WorkloadMin, int? WorkloadMax, decimal? RatingMin, string? Sort, int Page, int PageSize, bool? Locked = null);

/// <summary>Stable error codes of the admin user management (409 conflicts, 422 business rules, 400 <c>validation_failed</c>).</summary>
public static class AdminUserErrors
{
    public static readonly Error NotFound = new("not_found", "The account does not exist.");
    public static readonly Error EmailTaken = new("email_already_registered", "This email is already used by another account.");
    public static readonly Error MobileTaken = new("mobile_already_registered", "This mobile number is already used by another account.");
    public static readonly Error ActiveAssignments = new("freelancer_has_active_assignments", "The freelancer has active assignments. Reassign or cancel those services first (BR-22).");
    public static readonly Error LastAdmin = new("last_active_admin", "The last active admin cannot be deactivated.");
    public static readonly Error OwnAccount = new("cannot_deactivate_self", "An admin cannot deactivate their own account.");
    public static readonly Error InvitationAccepted = new("invitation_already_accepted", "The invitation was already accepted.");

    public static Error Invalid(Dictionary<string, string[]> errors) => new("validation_failed", "One or more fields are invalid.", errors);

    public static Error RoleMismatch(Dictionary<string, string[]> errors) => new("service_role_mismatch", "An enabled service needs the matching work role (Design: Designer, Implementation: Implementer).", errors);
}
