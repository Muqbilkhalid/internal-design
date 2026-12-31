using System.Globalization;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Identity.Infrastructure;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

/// <summary>
/// Admin user management (FR-12..FR-17, BR-22): freelancers, admins and clients. Every change writes its audit row in the
/// same SaveChanges (see <see cref="IAuditLog"/>). Invitations go out by <see cref="IEmailSender"/> after the save.
/// </summary>
public sealed partial class AdminUserService(
    AppDbContext db,
    IAuditLog audit,
    ActionTokenService actionTokens,
    IEmailSender email,
    ActiveUserGuard activeGuard,
    IOptions<AuthOptions> authOptions,
    TimeProvider clock,
    ILogger<AdminUserService> logger)
{
    public const int MaxPageSize = 100;
    public const int InvitationDays = 7;
    private const string FreelancerRole = "FREELANCER";
    private const string AdminRole = "ADMIN";
    private const string ClientRole = "CLIENT";
    private static readonly string[] OpenAssignmentStates = ["OFFERED", "AWAITING_CLIENT_APPROVAL", "ACTIVE"];

    private sealed record CityRow(Guid Id, string Code, string NameAr, string NameEn, bool IsActive);

    private sealed record ServiceRow(Guid Id, string Code, string NameAr, string NameEn, string ServiceType, bool IsActive);

    // ------------------------------------------------------------------ shared helpers

    private static string Pascal(string value) => value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..].ToLowerInvariant();

    private static string ApiRole(string workRole) => Pascal(workRole);

    private static string StatusOf(AppUser u) => u.Status == UserStatus.Active && u.PasswordHash is null && u.InvitedAt is not null ? "INVITED" : u.Status;

    private static string? NormalizeLanguage(string? value)
        => string.IsNullOrWhiteSpace(value) ? "AR" : value.Trim().ToUpperInvariant() is "AR" or "EN" ? value.Trim().ToUpperInvariant() : null;

    private static bool IsPlausibleEmail(string value)
        => value.Length <= 256 && MailAddress.TryCreate(value, out var address) && address.Address == value && value.Contains('.', StringComparison.Ordinal);

    private IQueryable<AppUser> UsersWithRole(string role)
        => db.Set<AppUser>().AsNoTracking()
            .Where(u => db.Set<RoleGrant>().Any(g => g.UserId == u.Id && g.Role == role && g.RevokedAt == null));

    private static IQueryable<AppUser> ApplyStatus(IQueryable<AppUser> query, string? status)
        => status?.Trim().ToUpperInvariant() switch
        {
            "ACTIVE" => query.Where(u => u.Status == UserStatus.Active && (u.PasswordHash != null || u.InvitedAt == null)),
            "INVITED" => query.Where(u => u.Status == UserStatus.Active && u.PasswordHash == null && u.InvitedAt != null),
            "DEACTIVATED" => query.Where(u => u.Status == UserStatus.Deactivated),
            _ => query,
        };

    /// <summary><c>locked=true</c>: only accounts whose lock is in force; <c>locked=false</c>: only the others.</summary>
    private IQueryable<AppUser> ApplyLocked(IQueryable<AppUser> query, bool? locked)
    {
        var now = clock.GetUtcNow();
        return locked switch
        {
            true => query.Where(u => u.LockedUntil != null && u.LockedUntil > now),
            false => query.Where(u => u.LockedUntil == null || u.LockedUntil <= now),
            _ => query,
        };
    }

    private static IQueryable<AppUser> ApplySearch(IQueryable<AppUser> query, string? q)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return query;
        }

        var text = q.Trim();
        var normalized = SearchText.Normalize(text);
        var upper = text.ToUpperInvariant();
        return query.Where(u => EF.Property<string>(u, "FullNameSearch").Contains(normalized)
            || (u.NormalizedEmail != null && u.NormalizedEmail.Contains(upper))
            || (u.MobileE164 != null && u.MobileE164.Contains(text)));
    }

    private static Dictionary<string, string[]>? PagingErrors(int page, int pageSize)
    {
        var errors = new Dictionary<string, string[]>();
        if (page < 1) { errors["page"] = ["min_1"]; }
        if (pageSize is < 1 or > MaxPageSize) { errors["pageSize"] = ["range_1_100"]; }
        return errors.Count == 0 ? null : errors;
    }

    private static string? ValidStatusFilter(string? status)
        => string.IsNullOrWhiteSpace(status) || status.Trim().ToUpperInvariant() is "ACTIVE" or "INVITED" or "DEACTIVATED" ? null : "invalid";

    private AdminUserItem ToItem(AppUser u)
    {
        var l = Lock(u);
        return new(u.Id, u.FullName, u.Email, u.MobileE164, StatusOf(u), u.PreferredLanguage, u.CreatedAt, u.InvitedAt, u.LastSignInAt, l.IsLocked, l.Reason, l.Until, l.At);
    }

    /// <summary>The lock as the admin sees it: only while it is still in force (an expired lock lifts itself on the next sign-in).</summary>
    private (bool IsLocked, string? Reason, DateTimeOffset? Until, DateTimeOffset? At) Lock(AppUser u)
        => u.LockedUntil is { } until && until > clock.GetUtcNow() ? (true, u.LockReason, until, u.LockedAt) : (false, null, null, null);

    private async Task<Result<AppUser>> LoadAsync(Guid id, string role, CancellationToken ct)
    {
        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == id, ct);
        var ok = user is not null && await db.Set<RoleGrant>().AnyAsync(g => g.UserId == id && g.Role == role && g.RevokedAt == null, ct);
        return ok ? Result.Success(user!) : Result.Failure<AppUser>(AdminUserErrors.NotFound);
    }

    /// <summary>Email and mobile must be free (BR-01: a client's contact details cannot be reused for a freelancer or admin either).</summary>
    private async Task<Error?> CheckContactFreeAsync(string email, string? mobile, Guid? exceptUserId, CancellationToken ct)
    {
        var normalized = email.ToUpperInvariant();
        if (await db.Set<AppUser>().AnyAsync(u => u.NormalizedEmail == normalized && u.Id != exceptUserId, ct))
        {
            return AdminUserErrors.EmailTaken;
        }

        if (mobile is not null && await db.Set<AppUser>().AnyAsync(u => u.MobileE164 == mobile && u.Id != exceptUserId, ct))
        {
            return AdminUserErrors.MobileTaken;
        }

        return null;
    }

    private static Error? UniqueViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
            ? pg.ConstraintName?.Contains("mobile", StringComparison.Ordinal) == true ? AdminUserErrors.MobileTaken : AdminUserErrors.EmailTaken
            : null;

    private async Task<int> OpenAssignmentsAsync(Guid freelancerId, CancellationToken ct)
        => await db.Database.SqlQuery<int>($"select count(*)::int as \"Value\" from app.service_assignments where freelancer_id = {freelancerId} and state = any({OpenAssignmentStates})").SingleAsync(ct);

    // ------------------------------------------------------------------ invitations

    private async Task SendInvitationAsync(AppUser user, ActionTokenService.Issued issued, string roleName, CancellationToken ct)
    {
        var link = $"{authOptions.Value.WebBaseUrl.TrimEnd('/')}/auth/invitation?token={issued.Token}";
        var (subject, body) = InvitationEmail.Build(user.PreferredLanguage, user.FullName, roleName, link, InvitationDays);
        try
        {
            await email.SendAsync(new EmailMessage(user.Email!, "invitation", user.PreferredLanguage, subject, body,
                new Dictionary<string, string> { ["token"] = issued.Token, ["link"] = link, ["role"] = roleName }), ct);
        }
#pragma warning disable CA1031 // a failing sender must not fail the admin action; the admin can resend
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Sending the invitation email failed");
        }
    }

    /// <summary>New invitation token for a user who has not accepted yet; the previous token is invalidated. Admin or freelancer only.</summary>
    private async Task<Result> ResendAsync(CurrentUser actor, Guid id, string role, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, role, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure(loaded.Error);
        }

        var user = loaded.Value;
        if (user.PasswordHash is not null || user.Email is null)   // accepting the invitation sets the password
        {
            return Result.Failure(AdminUserErrors.InvitationAccepted);
        }

        if (user.Status != UserStatus.Active)
        {
            return Result.Failure(AuthService.Deactivated);
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await actionTokens.InvalidateOpenAsync(id, ActionPurposes.Invitation, ct);
        var issued = actionTokens.Add(id, ActionPurposes.Invitation, TimeSpan.FromDays(InvitationDays), withCode: false, actor.Id);
        user.InvitedAt = clock.GetUtcNow();
        audit.Record(actor, new AuditEntry("INVITATION_RESENT", AuditEntityTypes.User, id, After: new { Role = role, user.Email }));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await SendInvitationAsync(user, issued, Pascal(role), ct);
        return Result.Success();
    }

    // ------------------------------------------------------------------ freelancers: validation and lookups

    private sealed record ValidFreelancer(
        string FullName, string Email, string? Mobile, string Language, string? Bio,
        IReadOnlyList<Guid> CityIds, IReadOnlyList<string> WorkRoles, IReadOnlyList<Guid> ServiceIds);

    private async Task<(ValidFreelancer? Value, Error? Error)> ValidateFreelancerAsync(FreelancerRequest? request, bool create, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            errors["body"] = ["required"];
            return (null, AdminUserErrors.Invalid(errors));
        }

        var name = request.FullName?.Trim();
        if (string.IsNullOrEmpty(name)) { errors["fullName"] = ["required"]; }
        else if (name.Length > 200) { errors["fullName"] = ["max_200"]; }

        var mail = request.Email?.Trim();
        if (create && (string.IsNullOrEmpty(mail) || !IsPlausibleEmail(mail))) { errors["email"] = [string.IsNullOrEmpty(mail) ? "required" : "invalid"]; }

        string? mobile = null;
        if (!string.IsNullOrWhiteSpace(request.Mobile))
        {
            mobile = SaudiMobile.Normalize(request.Mobile);
            if (mobile is null) { errors["mobile"] = ["invalid_saudi_mobile"]; }
        }
        else if (create)
        {
            errors["mobile"] = ["required"];
        }

        var language = NormalizeLanguage(request.PreferredLanguage);
        if (language is null) { errors["preferredLanguage"] = ["invalid"]; }

        var bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
        if (bio is { Length: > 1000 }) { errors["bio"] = ["max_1000"]; }

        var roles = new List<string>();
        foreach (var role in request.WorkRoles ?? [])
        {
            var upper = role?.Trim().ToUpperInvariant();
            if (upper is not ("DESIGNER" or "IMPLEMENTER")) { errors["workRoles"] = ["invalid"]; }
            else if (!roles.Contains(upper)) { roles.Add(upper); }
        }

        if (roles.Count == 0 && !errors.ContainsKey("workRoles")) { errors["workRoles"] = ["at_least_one"]; }   // BR-03

        var cityIds = (request.CityIds ?? []).Distinct().ToList();
        var serviceIds = (request.ServiceIds ?? []).Distinct().ToList();
        if (cityIds.Count == 0) { errors["cityIds"] = ["at_least_one"]; }      // P3M6-7
        if (serviceIds.Count == 0) { errors["serviceIds"] = ["at_least_one"]; }
        if (cityIds.Count > 0)
        {
            var found = await db.Database.SqlQuery<CityRow>($"select id, code, name_ar, name_en, is_active from app.cities where id = any({cityIds.ToArray()})").ToListAsync(ct);
            if (found.Count != cityIds.Count || found.Any(c => !c.IsActive)) { errors["cityIds"] = ["unknown_or_inactive"]; }
        }

        Dictionary<string, string[]>? mismatch = null;
        if (serviceIds.Count > 0)
        {
            var found = await db.Database.SqlQuery<ServiceRow>($"select id, code, name_ar, name_en, service_type, is_active from app.catalog_services where id = any({serviceIds.ToArray()})").ToListAsync(ct);
            if (found.Count != serviceIds.Count || found.Any(s => !s.IsActive)) { errors["serviceIds"] = ["unknown_or_inactive"]; }
            else if (roles.Count > 0 && found.Any(s => (s.ServiceType == "DESIGN" && !roles.Contains("DESIGNER")) || (s.ServiceType == "IMPLEMENTATION" && !roles.Contains("IMPLEMENTER"))))
            {
                mismatch = new Dictionary<string, string[]> { ["serviceIds"] = ["role_mismatch"] };
            }
        }

        if (errors.Count > 0)
        {
            return (null, AdminUserErrors.Invalid(errors));
        }

        if (mismatch is not null)
        {
            return (null, AdminUserErrors.RoleMismatch(mismatch));
        }

        return (new ValidFreelancer(name!, mail?.ToLowerInvariant() ?? string.Empty, mobile, language!, bio, cityIds, roles, serviceIds), null);
    }

    private static object Snapshot(AppUser u, string? bio, IEnumerable<string> roles, IEnumerable<Guid> services, IEnumerable<Guid> cities) => new
    {
        u.FullName,
        u.Email,
        Mobile = u.MobileE164,
        u.PreferredLanguage,
        Status = StatusOf(u),
        Bio = bio,
        WorkRoles = roles.Order().ToArray(),
        ServiceIds = services.Order().ToArray(),
        CityIds = cities.Order().ToArray(),
    };

    private static object Snapshot(AppUser u) => new { u.FullName, u.Email, Mobile = u.MobileE164, u.PreferredLanguage, Status = StatusOf(u) };

    // ------------------------------------------------------------------ freelancers

    public async Task<Result<FreelancerDetail>> CreateFreelancerAsync(CurrentUser actor, FreelancerRequest? request, CancellationToken ct)
    {
        var (value, error) = await ValidateFreelancerAsync(request, create: true, ct);
        if (value is null)
        {
            return Result.Failure<FreelancerDetail>(error!);
        }

        if (await CheckContactFreeAsync(value.Email, value.Mobile, null, ct) is { } taken)
        {
            return Result.Failure<FreelancerDetail>(taken);
        }

        var now = clock.GetUtcNow();
        var id = Guid.CreateVersion7();
        var user = new AppUser
        {
            Id = id,
            UserName = id.ToString(),
            NormalizedUserName = id.ToString(),
            FullName = value.FullName,
            Email = value.Email,
            NormalizedEmail = value.Email.ToUpperInvariant(),
            MobileE164 = value.Mobile,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            PreferredLanguage = value.Language,
            Status = UserStatus.Active,
            InvitedAt = now,
            CreatedAt = now,
        };
        db.Add(user);
        db.Add(new RoleGrant { Id = Guid.CreateVersion7(), UserId = id, Role = FreelancerRole, GrantedAt = now, GrantedBy = actor.Id });
        db.Add(new FreelancerProfile { UserId = id, Bio = value.Bio });
        AddLinks(id, actor.Id, now, value.WorkRoles, value.ServiceIds, value.CityIds);
        var issued = actionTokens.Add(id, ActionPurposes.Invitation, TimeSpan.FromDays(InvitationDays), withCode: false, actor.Id);
        audit.Record(actor, new AuditEntry("FREELANCER_CREATED", AuditEntityTypes.FreelancerProfile, id, After: Snapshot(user, value.Bio, value.WorkRoles, value.ServiceIds, value.CityIds)));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (UniqueViolation(ex) is { } conflict)
        {
            db.ChangeTracker.Clear();
            return Result.Failure<FreelancerDetail>(conflict);
        }

        await SendInvitationAsync(user, issued, "Freelancer", ct);
        return await GetFreelancerAsync(id, ct);
    }

    private void AddLinks(Guid id, Guid actorId, DateTimeOffset now, IEnumerable<string> roles, IEnumerable<Guid> services, IEnumerable<Guid> cities)
    {
        foreach (var role in roles) { db.Add(new FreelancerWorkRole { FreelancerId = id, WorkRole = role, GrantedAt = now, GrantedBy = actorId }); }
        foreach (var service in services) { db.Add(new FreelancerServiceLink { FreelancerId = id, CatalogServiceId = service, EnabledAt = now, EnabledBy = actorId }); }
        foreach (var city in cities) { db.Add(new FreelancerCityLink { FreelancerId = id, CityId = city }); }
    }

    public async Task<Result<FreelancerDetail>> UpdateFreelancerAsync(CurrentUser actor, Guid id, FreelancerRequest? request, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, FreelancerRole, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<FreelancerDetail>(loaded.Error);
        }

        var user = loaded.Value;
        var (value, error) = await ValidateFreelancerAsync(request, create: false, ct);
        if (value is null)
        {
            return Result.Failure<FreelancerDetail>(error!);
        }

        if (!string.IsNullOrEmpty(value.Email) && !string.Equals(value.Email, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<FreelancerDetail>(AdminUserErrors.Invalid(new Dictionary<string, string[]> { ["email"] = ["cannot_change"] }));
        }

        if (value.Mobile is not null && value.Mobile != user.MobileE164 && await db.Set<AppUser>().AnyAsync(u => u.MobileE164 == value.Mobile && u.Id != id, ct))
        {
            return Result.Failure<FreelancerDetail>(AdminUserErrors.MobileTaken);
        }

        var profile = await db.Set<FreelancerProfile>().FirstAsync(p => p.UserId == id, ct);
        var roles = await db.Set<FreelancerWorkRole>().Where(r => r.FreelancerId == id).ToListAsync(ct);
        var services = await db.Set<FreelancerServiceLink>().Where(s => s.FreelancerId == id).ToListAsync(ct);
        var cities = await db.Set<FreelancerCityLink>().Where(c => c.FreelancerId == id).ToListAsync(ct);
        var before = Snapshot(user, profile.Bio, roles.Select(r => r.WorkRole), services.Select(s => s.CatalogServiceId), cities.Select(c => c.CityId));

        user.FullName = value.FullName;
        user.PreferredLanguage = value.Language;
        if (value.Mobile is not null && value.Mobile != user.MobileE164)
        {
            user.MobileE164 = value.Mobile;
            user.MobileConfirmed = false;
        }

        profile.Bio = value.Bio;
        var now = clock.GetUtcNow();
        db.RemoveRange(roles.Where(r => !value.WorkRoles.Contains(r.WorkRole)));
        db.RemoveRange(services.Where(s => !value.ServiceIds.Contains(s.CatalogServiceId)));
        db.RemoveRange(cities.Where(c => !value.CityIds.Contains(c.CityId)));
        foreach (var role in value.WorkRoles.Where(r => roles.All(x => x.WorkRole != r))) { db.Add(new FreelancerWorkRole { FreelancerId = id, WorkRole = role, GrantedAt = now, GrantedBy = actor.Id }); }
        foreach (var service in value.ServiceIds.Where(s => services.All(x => x.CatalogServiceId != s))) { db.Add(new FreelancerServiceLink { FreelancerId = id, CatalogServiceId = service, EnabledAt = now, EnabledBy = actor.Id }); }
        foreach (var city in value.CityIds.Where(c => cities.All(x => x.CityId != c))) { db.Add(new FreelancerCityLink { FreelancerId = id, CityId = city }); }
        audit.Record(actor, new AuditEntry("FREELANCER_UPDATED", AuditEntityTypes.FreelancerProfile, id, before,
            Snapshot(user, value.Bio, value.WorkRoles, value.ServiceIds, value.CityIds)));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (UniqueViolation(ex) is { } conflict)
        {
            db.ChangeTracker.Clear();
            return Result.Failure<FreelancerDetail>(conflict);
        }

        activeGuard.Invalidate(id);
        return await GetFreelancerAsync(id, ct);
    }

    public async Task<Result<FreelancerDetail>> GetFreelancerAsync(Guid id, CancellationToken ct)
    {
        var user = await UsersWithRole(FreelancerRole).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return Result.Failure<FreelancerDetail>(AdminUserErrors.NotFound);
        }

        var bio = await db.Set<FreelancerProfile>().AsNoTracking().Where(p => p.UserId == id).Select(p => p.Bio).FirstOrDefaultAsync(ct);
        var roles = await db.Set<FreelancerWorkRole>().AsNoTracking().Where(r => r.FreelancerId == id).Select(r => r.WorkRole).ToListAsync(ct);
        var cityIds = await db.Set<FreelancerCityLink>().AsNoTracking().Where(c => c.FreelancerId == id).Select(c => c.CityId).ToArrayAsync(ct);
        var serviceIds = await db.Set<FreelancerServiceLink>().AsNoTracking().Where(s => s.FreelancerId == id).Select(s => s.CatalogServiceId).ToArrayAsync(ct);
        var cities = await db.Database.SqlQuery<CityRow>($"select id, code, name_ar, name_en, is_active from app.cities where id = any({cityIds}) order by display_order, code").ToListAsync(ct);
        var services = await db.Database.SqlQuery<ServiceRow>($"select id, code, name_ar, name_en, service_type, is_active from app.catalog_services where id = any({serviceIds}) order by display_order, code").ToListAsync(ct);
        var overview = await db.Set<FreelancerOverview>().AsNoTracking().FirstOrDefaultAsync(o => o.FreelancerId == id, ct);
        return Result.Success(new FreelancerDetail(
            user.Id, user.FullName, user.Email, user.MobileE164, StatusOf(user), user.PreferredLanguage, bio,
            roles.Order().Select(ApiRole).ToList(),
            services.Select(s => new NamedRef(s.Id, s.Code, s.NameAr, s.NameEn)).ToList(),
            cities.Select(c => new NamedRef(c.Id, c.Code, c.NameAr, c.NameEn)).ToList(),
            overview?.OpenWorkload ?? 0, overview?.PendingOffers ?? 0, overview?.AvgRating, overview?.RatingsCount ?? 0,
            user.CreatedAt, user.InvitedAt, user.LastSignInAt, user.StatusReason,
            Lock(user).IsLocked, Lock(user).Reason, Lock(user).Until, Lock(user).At));
    }

    public async Task<Result<PagedResult<FreelancerListItem>>> ListFreelancersAsync(FreelancerFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var errors = PagingErrors(filter.Page, filter.PageSize) ?? [];
        if (ValidStatusFilter(filter.Status) is { } bad) { errors["status"] = [bad]; }
        var roles = (filter.Roles ?? []).Select(r => r.Trim().ToUpperInvariant()).Where(r => r.Length > 0).ToList();
        if (roles.Any(r => r is not ("DESIGNER" or "IMPLEMENTER"))) { errors["roles"] = ["invalid"]; }
        if (filter.WorkloadMin < 0) { errors["workloadMin"] = ["min_0"]; }
        if (filter.RatingMin is < 0 or > 5) { errors["ratingMin"] = ["range_0_5"]; }
        if (errors.Count > 0)
        {
            return Result.Failure<PagedResult<FreelancerListItem>>(AdminUserErrors.Invalid(errors));
        }

        var query = ApplyLocked(ApplySearch(ApplyStatus(UsersWithRole(FreelancerRole), filter.Status), filter.Q), filter.Locked);
        if (roles.Count > 0) { query = query.Where(u => db.Set<FreelancerWorkRole>().Any(r => r.FreelancerId == u.Id && roles.Contains(r.WorkRole))); }
        if (filter.ServiceIds is { Count: > 0 } sids) { query = query.Where(u => db.Set<FreelancerServiceLink>().Any(s => s.FreelancerId == u.Id && sids.Contains(s.CatalogServiceId))); }
        if (filter.CityIds is { Count: > 0 } cids) { query = query.Where(u => db.Set<FreelancerCityLink>().Any(c => c.FreelancerId == u.Id && cids.Contains(c.CityId))); }
        if (filter.WorkloadMin is { } wmin) { query = query.Where(u => db.Set<FreelancerOverview>().Any(o => o.FreelancerId == u.Id && o.OpenWorkload >= wmin)); }
        if (filter.WorkloadMax is { } wmax) { query = query.Where(u => db.Set<FreelancerOverview>().Any(o => o.FreelancerId == u.Id && o.OpenWorkload <= wmax)); }
        // P6M2-6: rating sort / filter read the maintained summary (one primary-key row per freelancer), not the view that aggregates all ratings
        if (filter.RatingMin is { } rmin) { query = query.Where(u => db.Set<FreelancerRatingSummary>().Any(o => o.FreelancerId == u.Id && o.AvgRating >= rmin)); }

        var ordered = filter.Sort?.Trim().ToLowerInvariant() switch
        {
            "name" => query.OrderBy(u => EF.Property<string>(u, "FullNameSearch")).ThenBy(u => u.Id),
            // P7M3-3: read the maintained workload table (one primary-key row per freelancer), not the grouped view
            "workload" => query.OrderBy(u => db.Set<FreelancerWorkload>().Where(o => o.FreelancerId == u.Id).Select(o => o.OpenWorkload).FirstOrDefault()).ThenBy(u => u.Id),
            "-rating" or "rating" => query
                .OrderBy(u => !db.Set<FreelancerRatingSummary>().Any(o => o.FreelancerId == u.Id))   // unrated freelancers last
                .ThenByDescending(u => db.Set<FreelancerRatingSummary>().Where(o => o.FreelancerId == u.Id).Select(o => o.AvgRating).FirstOrDefault())
                .ThenBy(u => u.Id),
            _ => query.OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id),
        };

        var total = await query.CountAsync(ct);
        var users = await ordered.Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize).ToListAsync(ct);
        var ids = users.Select(u => u.Id).ToArray();
        var roleRows = await db.Set<FreelancerWorkRole>().AsNoTracking().Where(r => ids.Contains(r.FreelancerId)).Select(r => new { r.FreelancerId, r.WorkRole }).ToListAsync(ct);
        var serviceRows = await db.Set<FreelancerServiceLink>().AsNoTracking().Where(s => ids.Contains(s.FreelancerId)).Select(s => new { s.FreelancerId, s.CatalogServiceId }).ToListAsync(ct);
        var cityRows = await db.Set<FreelancerCityLink>().AsNoTracking().Where(c => ids.Contains(c.FreelancerId)).Select(c => new { c.FreelancerId, c.CityId }).ToListAsync(ct);
        var overviews = await db.Set<FreelancerOverview>().AsNoTracking().Where(o => ids.Contains(o.FreelancerId)).ToDictionaryAsync(o => o.FreelancerId, ct);
        var items = users.Select(u =>
        {
            overviews.TryGetValue(u.Id, out var o);
            return new FreelancerListItem(
                u.Id, u.FullName, u.Email, u.MobileE164, StatusOf(u), u.PreferredLanguage,
                roleRows.Where(r => r.FreelancerId == u.Id).Select(r => ApiRole(r.WorkRole)).Order().ToList(),
                serviceRows.Where(s => s.FreelancerId == u.Id).Select(s => s.CatalogServiceId).ToList(),
                cityRows.Where(c => c.FreelancerId == u.Id).Select(c => c.CityId).ToList(),
                o?.OpenWorkload ?? 0, o?.PendingOffers ?? 0, o?.AvgRating, o?.RatingsCount ?? 0, u.CreatedAt, u.LastSignInAt,
                Lock(u).IsLocked, Lock(u).Reason, Lock(u).Until, Lock(u).At);
        }).ToList();
        return Result.Success(new PagedResult<FreelancerListItem>(items, filter.Page, filter.PageSize, total));
    }

    public Task<Result> ResendFreelancerInvitationAsync(CurrentUser actor, Guid id, CancellationToken ct) => ResendAsync(actor, id, FreelancerRole, ct);
}

/// <summary>Invitation email texts in Arabic and English (the Arabic labels are drafts until the client approves them).</summary>
internal static class InvitationEmail
{
    public static (string Subject, string Body) Build(string language, string name, string role, string link, int days)
    {
        var d = days.ToString(CultureInfo.InvariantCulture);
        return language == "AR"
            ? ("دعوة للانضمام إلى المنصة",
                $"مرحباً {name}،\n\nتمت دعوتك للانضمام إلى المنصة بصفة ({(role == "Admin" ? "مشرف" : "مستقل")}).\nلتعيين كلمة المرور وتفعيل حسابك افتح الرابط: {link}\n\nالرابط صالح لمدة {d} أيام.")
            : ("You are invited to the platform",
                $"Hello {name},\n\nYou have been invited to join the platform as {role}.\nTo set your password and activate your account open this link: {link}\n\nThe link is valid for {d} days.");
    }
}
