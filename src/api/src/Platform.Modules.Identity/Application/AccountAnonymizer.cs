using Microsoft.EntityFrameworkCore;
using Platform.Modules.Identity.Domain;
using Platform.Persistence;

namespace Platform.Modules.Identity.Application;

/// <summary>
/// Closes an account and removes its personal data (FR-10 option A): sessions revoked, logins, codes, devices and
/// notifications deleted, residual personal data cleared, the user row anonymized. Projects, history, ratings, audit and
/// the consent record stay. Used by the client's own deletion and by the unverified sign-up cleanup (p8 M7). The caller
/// owns the transaction, adds its audit event and saves.
/// </summary>
internal static class AccountAnonymizer
{
    public static async Task AnonymizeAsync(AppDbContext db, AppUser user, DateTimeOffset now, CancellationToken ct)
    {
        var userId = user.Id;
        var mobile = user.MobileE164;
        var emailAddress = user.Email;
        await db.Set<RefreshToken>().Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, "ACCOUNT_DELETED"), ct);
        await db.Set<ExternalLogin>().Where(l => l.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<UserActionToken>().Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<OtpRequest>().Where(r => r.UserId == userId || (mobile != null && r.Destination == mobile) || (emailAddress != null && r.Destination == emailAddress)).ExecuteDeleteAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM app.user_devices WHERE user_id = {userId}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM app.notification_preferences WHERE user_id = {userId}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM app.notifications WHERE user_id = {userId}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM app.user_claims WHERE user_id = {userId}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM app.user_tokens WHERE user_id = {userId}", ct);
        // P3M1-3: residual personal data in rows that stay (revoked tokens, consent proof, provider error text)
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE app.refresh_tokens SET created_ip = NULL WHERE user_id = {userId}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE app.consents SET ip = NULL WHERE user_id = {userId}", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE app.notification_dispatches SET last_error = NULL WHERE recipient_user_id = {userId}", ct);

        user.FullName = user.PreferredLanguage == "AR" ? "مستخدم محذوف" : "Deleted user";
        user.Email = null;
        user.NormalizedEmail = null;
        user.EmailConfirmed = false;
        user.MobileE164 = null;
        user.MobileConfirmed = false;
        user.PasswordHash = null;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.TwoFactorEnabled = false;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        // p11 code lock (P11-DB-8): nothing of the lock survives the account.
        user.ConsecutiveFailedCodes = 0;
        user.LockedUntil = null;
        user.LockedAt = null;
        user.LockReason = null;
        user.Status = UserStatus.Deleted;
        user.StatusChangedAt = now;
        user.AnonymizedAt = now;
    }
}
