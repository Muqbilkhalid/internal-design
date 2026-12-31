using Microsoft.EntityFrameworkCore;
using Platform.Modules.Identity.Domain;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

public sealed partial class AdminUserService
{
    private sealed record CountRow(string Key, int Count);

    // ------------------------------------------------------------------ admins (FR-14)

    public async Task<Result<AdminUserItem>> InviteAdminAsync(CurrentUser actor, AdminInviteRequest? request, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            errors["body"] = ["required"];
            return Result.Failure<AdminUserItem>(AdminUserErrors.Invalid(errors));
        }

        var name = request.FullName?.Trim();
        if (string.IsNullOrEmpty(name)) { errors["fullName"] = ["required"]; }
        else if (name.Length > 200) { errors["fullName"] = ["max_200"]; }

        var mail = request.Email?.Trim();
        if (string.IsNullOrEmpty(mail) || !IsPlausibleEmail(mail)) { errors["email"] = [string.IsNullOrEmpty(mail) ? "required" : "invalid"]; }

        string? mobile = null;
        if (!string.IsNullOrWhiteSpace(request.Mobile) && (mobile = SaudiMobile.Normalize(request.Mobile)) is null) { errors["mobile"] = ["invalid_saudi_mobile"]; }

        var language = NormalizeLanguage(request.PreferredLanguage);
        if (language is null) { errors["preferredLanguage"] = ["invalid"]; }
        if (errors.Count > 0)
        {
            return Result.Failure<AdminUserItem>(AdminUserErrors.Invalid(errors));
        }

        mail = mail!.ToLowerInvariant();
        if (await CheckContactFreeAsync(mail, mobile, null, ct) is { } taken)
        {
            return Result.Failure<AdminUserItem>(taken);
        }

        var now = clock.GetUtcNow();
        var id = Guid.CreateVersion7();
        var user = new AppUser
        {
            Id = id,
            UserName = id.ToString(),
            NormalizedUserName = id.ToString(),
            FullName = name!,
            Email = mail,
            NormalizedEmail = mail.ToUpperInvariant(),
            MobileE164 = mobile,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            PreferredLanguage = language!,
            Status = UserStatus.Active,
            InvitedAt = now,
            CreatedAt = now,
        };
        db.Add(user);
        db.Add(new RoleGrant { Id = Guid.CreateVersion7(), UserId = id, Role = AdminRole, GrantedAt = now, GrantedBy = actor.Id });
        var issued = actionTokens.Add(id, ActionPurposes.Invitation, TimeSpan.FromDays(InvitationDays), withCode: false, actor.Id);
        audit.Record(actor, new AuditEntry("ADMIN_CREATED", AuditEntityTypes.User, id, After: Snapshot(user)));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex) when (UniqueViolation(ex) is { } conflict)
        {
            db.ChangeTracker.Clear();
            return Result.Failure<AdminUserItem>(conflict);
        }

        await SendInvitationAsync(user, issued, "Admin", ct);
        return Result.Success(ToItem(user));
    }

    public Task<Result> ResendAdminInvitationAsync(CurrentUser actor, Guid id, CancellationToken ct) => ResendAsync(actor, id, AdminRole, ct);

    public Task<Result<PagedResult<AdminUserItem>>> ListAdminsAsync(string? q, string? status, int page, int pageSize, CancellationToken ct, bool? locked = null)
        => ListAsync(AdminRole, q, status, page, pageSize, ct, locked);

    public Task<Result<PagedResult<AdminUserItem>>> ListClientsAsync(string? q, string? status, int page, int pageSize, CancellationToken ct, bool? locked = null)
        => ListAsync(ClientRole, q, status, page, pageSize, ct, locked);

    private async Task<Result<PagedResult<AdminUserItem>>> ListAsync(string role, string? q, string? status, int page, int pageSize, CancellationToken ct, bool? locked = null)
    {
        var errors = PagingErrors(page, pageSize) ?? [];
        if (ValidStatusFilter(status) is { } bad) { errors["status"] = [bad]; }
        if (errors.Count > 0)
        {
            return Result.Failure<PagedResult<AdminUserItem>>(AdminUserErrors.Invalid(errors));
        }

        var query = ApplyLocked(ApplySearch(ApplyStatus(UsersWithRole(role), status), q), locked);
        var total = await query.CountAsync(ct);
        var users = await query.OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return Result.Success(new PagedResult<AdminUserItem>(users.Select(ToItem).ToList(), page, pageSize, total));
    }

    // ------------------------------------------------------------------ clients (FR-15)

    public async Task<Result<ClientDetail>> GetClientAsync(Guid id, CancellationToken ct)
    {
        var user = await UsersWithRole(ClientRole).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return Result.Failure<ClientDetail>(AdminUserErrors.NotFound);
        }

        var counts = await db.Database.SqlQuery<CountRow>($"select status as key, count(*)::int as count from app.projects where client_id = {id} group by status").ToListAsync(ct);
        var consents = await db.Set<Consent>().AsNoTracking().Where(c => c.UserId == id).OrderBy(c => c.AcceptedAt)
            .Select(c => new ConsentInfo(c.DocumentType, c.DocumentVersion, c.AcceptedAt)).ToListAsync(ct);
        return Result.Success(new ClientDetail(
            user.Id, user.FullName, user.Email, user.EmailConfirmed, user.MobileE164, user.MobileConfirmed, StatusOf(user), user.PreferredLanguage,
            user.CreatedAt, user.LastSignInAt, user.StatusReason, counts.ToDictionary(c => c.Key, c => c.Count), consents,
            Lock(user).IsLocked, Lock(user).Reason, Lock(user).Until, Lock(user).At));
    }

    // ------------------------------------------------------------------ unlock (p11 t4)

    /// <summary>
    /// Lifts an account lock early (any role). Idempotent: an account that is not locked answers 200 unchanged, with no audit row.
    /// Clears the lock columns and the failed-code counter; audit USER_UNLOCKED with the lock as "from" and no lock as "to".
    /// </summary>
    public async Task<Result<AdminUserItem>> UnlockAsync(CurrentUser actor, Guid id, CancellationToken ct)
    {
        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == id && u.Status != UserStatus.Deleted, ct);
        if (user is null)
        {
            return Result.Failure<AdminUserItem>(AdminUserErrors.NotFound);
        }

        var now = clock.GetUtcNow();
        var wasLocked = user.LockedUntil is not null || user.ConsecutiveFailedCodes > 0 || user.LockReason is not null;
        if (!wasLocked)
        {
            return Result.Success(ToItem(user));
        }

        var inForce = user.LockedUntil is { } until && until > now;
        var before = new { user.LockedUntil, user.LockReason, user.LockedAt, user.ConsecutiveFailedCodes };
        user.LockedUntil = null;
        user.LockedAt = null;
        user.LockReason = null;
        user.ConsecutiveFailedCodes = 0;
        if (inForce)
        {
            audit.Record(actor, new AuditEntry("USER_UNLOCKED", AuditEntityTypes.User, id, before,
                new { LockedUntil = (DateTimeOffset?)null, LockReason = (string?)null, LockedAt = (DateTimeOffset?)null, ConsecutiveFailedCodes = 0 }));
        }

        await db.SaveChangesAsync(ct);
        activeGuard.Invalidate(id);
        return Result.Success(ToItem(user));
    }

    // ------------------------------------------------------------------ deactivate / reactivate (FR-13..FR-16, BR-22)

    public Task<Result<AdminUserItem>> DeactivateFreelancerAsync(CurrentUser actor, Guid id, StatusChangeRequest? request, CancellationToken ct)
        => ChangeStatusAsync(actor, id, FreelancerRole, activate: false, request, ct);

    public Task<Result<AdminUserItem>> ReactivateFreelancerAsync(CurrentUser actor, Guid id, StatusChangeRequest? request, CancellationToken ct)
        => ChangeStatusAsync(actor, id, FreelancerRole, activate: true, request, ct);

    public Task<Result<AdminUserItem>> DeactivateAdminAsync(CurrentUser actor, Guid id, StatusChangeRequest? request, CancellationToken ct)
        => ChangeStatusAsync(actor, id, AdminRole, activate: false, request, ct);

    public Task<Result<AdminUserItem>> ReactivateAdminAsync(CurrentUser actor, Guid id, StatusChangeRequest? request, CancellationToken ct)
        => ChangeStatusAsync(actor, id, AdminRole, activate: true, request, ct);

    public Task<Result<AdminUserItem>> DeactivateClientAsync(CurrentUser actor, Guid id, StatusChangeRequest? request, CancellationToken ct)
        => ChangeStatusAsync(actor, id, ClientRole, activate: false, request, ct);

    public Task<Result<AdminUserItem>> ReactivateClientAsync(CurrentUser actor, Guid id, StatusChangeRequest? request, CancellationToken ct)
        => ChangeStatusAsync(actor, id, ClientRole, activate: true, request, ct);

    private async Task<Result<AdminUserItem>> ChangeStatusAsync(CurrentUser actor, Guid id, string role, bool activate, StatusChangeRequest? request, CancellationToken ct)
    {
        var reason = string.IsNullOrWhiteSpace(request?.Reason) ? null : request.Reason.Trim();
        if (reason is { Length: > 500 })
        {
            return Result.Failure<AdminUserItem>(AdminUserErrors.Invalid(new Dictionary<string, string[]> { ["reason"] = ["max_500"] }));
        }

        var loaded = await LoadAsync(id, role, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<AdminUserItem>(loaded.Error);
        }

        var user = loaded.Value;
        if (user.Status == UserStatus.Deleted)
        {
            return Result.Failure<AdminUserItem>(AdminUserErrors.NotFound);
        }

        var target = activate ? UserStatus.Active : UserStatus.Deactivated;
        if (user.Status == target)
        {
            return Result.Success(ToItem(user));   // already there: nothing to change, nothing to audit
        }

        if (role == AdminRole)
        {
            // An admin cannot deactivate their own account (checked first: 409 cannot_deactivate_self, nothing changes, no audit).
            if (id == actor.Id)
            {
                return Result.Failure<AdminUserItem>(AdminUserErrors.OwnAccount);
            }

            // Never leave the platform without an active admin.
            if (!activate && !await db.Set<AppUser>().AnyAsync(u => u.Id != id && u.Status == UserStatus.Active
                    && db.Set<RoleGrant>().Any(g => g.UserId == u.Id && g.Role == AdminRole && g.RevokedAt == null), ct))
            {
                return Result.Failure<AdminUserItem>(AdminUserErrors.LastAdmin);
            }
        }

        if (!activate && role == FreelancerRole && await OpenAssignmentsAsync(id, ct) > 0)
        {
            return Result.Failure<AdminUserItem>(AdminUserErrors.ActiveAssignments);   // BR-22
        }

        var now = clock.GetUtcNow();
        var before = Snapshot(user);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!activate)
        {
            // FR-16: every session ends now (refresh tokens); access tokens die with the guard (cache dropped below).
            await db.Set<RefreshToken>().Where(t => t.UserId == id && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, "DEACTIVATED"), ct);
        }

        user.Status = target;
        user.StatusChangedAt = now;
        user.StatusChangedBy = actor.Id;
        user.StatusReason = reason ?? (activate ? null : "Not specified");
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        audit.Record(actor, new AuditEntry(activate ? "USER_REACTIVATED" : "USER_DEACTIVATED", AuditEntityTypes.User, id, before, Snapshot(user), user.StatusReason));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        activeGuard.Invalidate(id);
        return Result.Success(ToItem(user));
    }
}
