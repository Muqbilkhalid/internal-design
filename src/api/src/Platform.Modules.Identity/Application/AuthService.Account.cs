using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Platform.Modules.Identity.Domain;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

/// <summary>Account self-service: profile and language (FR-11), account deletion (FR-10), PDPL export (NFR-13), OTP re-authentication.</summary>
public sealed partial class AuthService
{
    private static readonly Error ActiveServices = new("account_has_active_services",
        "The account cannot be deleted while a service is in progress, awaiting your review, delivered or in revision. Finish or cancel it first.");

    /// <summary>Changes the interface language (FR-11) and/or the display name. Emails and SMS use the new language from the next message on.</summary>
    public async Task<Result<MeResponse>> UpdateProfileAsync(Guid userId, UpdateProfileBody request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        string? language = null;
        if (request.PreferredLanguage is not null)
        {
            language = request.PreferredLanguage;
            if (language is not ("AR" or "EN"))
            {
                errors["preferredLanguage"] = ["invalid"];
            }
        }
        else
        {
            errors["preferredLanguage"] = ["required"];
        }

        var name = request.FullName?.Trim();
        if (name is not null && name.Length is < 1 or > 200)
        {
            errors["fullName"] = ["invalid"];
        }

        if (errors.Count > 0)
        {
            return Result.Failure<MeResponse>(new Error("validation_failed", "One or more fields are invalid.", errors));
        }

        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure<MeResponse>(new Error("not_found", "The account was not found."));
        }

        if (language is not null)
        {
            user.PreferredLanguage = language;
        }

        if (name is not null)
        {
            user.FullName = name;
        }

        await db.SaveChangesAsync(ct);
        return await GetMeAsync(userId, ct);
    }

    /// <summary>Sends a 6-digit code to the confirmed mobile number, to re-authenticate an account without a password (FR-10).</summary>
    public async Task<Result<OtpRequestedResponse>> RequestReauthOtpAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure<OtpRequestedResponse>(Unauthenticated);
        }

        if (!user.MobileConfirmed || user.MobileE164 is null)
        {
            return Result.Failure<OtpRequestedResponse>(new Error("no_confirmed_mobile", "The account has no confirmed mobile number. Use the password or a linked provider."));
        }

        var o = authOptions.Value;
        var now = clock.GetUtcNow();
        var recent = await db.Set<OtpRequest>().AsNoTracking()
            .Where(r => r.UserId == userId && r.Purpose == "REAUTH" && r.CreatedAt > now.AddDays(-1))
            .Select(r => r.CreatedAt).ToListAsync(ct);
        if (recent.Count >= o.OtpPerDay || recent.Any(c => c > now.AddSeconds(-o.OtpResendGapSeconds)))
        {
            return Result.Failure<OtpRequestedResponse>(new Error("rate_limited", "Wait a moment before asking for another code."));
        }

        await db.Set<OtpRequest>().Where(r => r.UserId == userId && r.Purpose == "REAUTH" && r.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ConsumedAt, now), ct);
        var id = Guid.NewGuid();
        var code = NewCode();
        db.Add(new OtpRequest
        {
            Id = id,
            UserId = userId,
            Purpose = "REAUTH",
            Channel = "SMS",
            Destination = user.MobileE164,
            CodeHash = actionTokens.HashOtp(id, code),
            MaxAttempts = (short)o.OtpMaxAttempts,
            ExpiresAt = now.AddMinutes(o.OtpMinutes),
            CreatedAt = now,
        });
        db.Add(NewEvent(userId, "OTP_REQUESTED", "SUCCESS", "reauth", "OTP"));
        await db.SaveChangesAsync(ct);

        var minutes = o.OtpMinutes.ToString(CultureInfo.InvariantCulture);
        var text = user.PreferredLanguage == "AR"
            ? $"رمز التحقق: {code}. صالح لمدة {minutes} دقائق. لا تشاركه مع أحد."
            : $"Your verification code is {code}. Valid for {minutes} minutes. Do not share it.";
        try
        {
            await sms.SendAsync(new SmsMessage(user.MobileE164, "otp-reauth", user.PreferredLanguage, text, new Dictionary<string, string> { ["code"] = code }), ct);
        }
#pragma warning disable CA1031 // the answer must not depend on the provider
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Sending the re-authentication SMS failed");
        }

        return Result.Success(new OtpRequestedResponse(o.OtpMinutes * 60, o.OtpResendGapSeconds));
    }

    private async Task<bool> VerifyReauthOtpAsync(Guid userId, string code, DateTimeOffset now, CancellationToken ct)
    {
        var otp = await db.Set<OtpRequest>().AsNoTracking()
            .Where(r => r.UserId == userId && r.Purpose == "REAUTH" && r.ConsumedAt == null && r.ExpiresAt > now)
            .OrderByDescending(r => r.CreatedAt).FirstOrDefaultAsync(ct);
        if (otp is null || otp.Attempts >= otp.MaxAttempts || code.Length != 6 || !code.All(char.IsAsciiDigit))
        {
            _ = actionTokens.HashOtp(Guid.Empty, code);
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(actionTokens.HashOtp(otp.Id, code), otp.CodeHash))
        {
            await db.Set<OtpRequest>().Where(r => r.Id == otp.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Attempts, r => (short)(r.Attempts + 1)), ct);
            db.Add(NewEvent(userId, "OTP_FAILED", "FAILURE", "reauth_bad_code", "OTP"));
            await db.SaveChangesAsync(ct);
            return false;
        }

        // The code works once even when two requests race.
        return await db.Set<OtpRequest>().Where(r => r.Id == otp.Id && r.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ConsumedAt, now), ct) == 1;
    }

    /// <summary>
    /// Deletes a client's account (FR-10): refused while a service is active, otherwise the personal data is anonymized,
    /// every session is ended and a security event is written. Projects, history and ratings stay (without the name) until
    /// the retention period ends (NFR-22).
    /// </summary>
    public async Task<Result> DeleteAccountAsync(Guid userId, string? reauthToken, CancellationToken ct)
    {
        if (await jwt.ValidateReauthTokenAsync(reauthToken) != userId)
        {
            return Result.Failure(ReauthRequired);
        }

        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure(new Error("not_found", "The account was not found."));
        }

        var isClient = await db.Set<RoleGrant>().AsNoTracking().AnyAsync(g => g.UserId == userId && g.Role == "CLIENT" && g.RevokedAt == null, ct);
        if (!isClient)
        {
            return Result.Failure(new Error("forbidden", "Only client accounts can be deleted here. Ask the platform team."));
        }

        var active = await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM app.project_services s JOIN app.projects p ON p.id = s.project_id
            WHERE p.client_id = {userId} AND s.status IN ('IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION')
            """).SingleAsync(ct);
        if (active > 0)
        {
            db.Add(NewEvent(userId, "ACCOUNT_DELETED", "FAILURE", "active_services", null));
            await db.SaveChangesAsync(ct);
            return Result.Failure(ActiveServices);
        }

        var now = clock.GetUtcNow();
        var mobile = user.MobileE164;
        var emailAddress = user.Email;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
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
        user.Status = UserStatus.Deleted;
        user.StatusChangedAt = now;
        user.AnonymizedAt = now;
        db.Add(NewEvent(userId, "ACCOUNT_DELETED", "SUCCESS", null, null));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        activeUsers.Invalidate(userId);   // the access token the caller holds stops working at once
        return Result.Success();
    }

    /// <summary>The personal data held about the caller (PDPL right of access), without secrets (no hashes, tokens or keys).</summary>
    public async Task<Result<PersonalDataExport>> ExportPersonalDataAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure<PersonalDataExport>(new Error("not_found", "The account was not found."));
        }

        var roles = await LoadRolesAsync(userId, ct);
        var logins = await db.Set<ExternalLogin>().AsNoTracking().Where(l => l.UserId == userId).OrderBy(l => l.CreatedAt)
            .Select(l => new ExportedLogin(l.LoginProvider, l.ProviderEmail, l.ProviderEmailVerified, l.CreatedAt, l.LastUsedAt)).ToListAsync(ct);
        var consents = await db.Set<Consent>().AsNoTracking().Where(c => c.UserId == userId).OrderBy(c => c.AcceptedAt)
            .Select(c => new ExportedConsent(c.DocumentType, c.DocumentVersion, c.Language, c.Channel, c.AcceptedAt)).ToListAsync(ct);
        var events = await db.Set<SecurityEvent>().AsNoTracking().Where(e => e.UserId == userId).OrderByDescending(e => e.OccurredAt).Take(500)
            .Select(e => new ExportedSecurityEvent(e.OccurredAt, e.EventType, e.Outcome, e.Method)).ToListAsync(ct);
        var projects = await db.Database.SqlQuery<ExportedProject>($"""
            SELECT p.id AS id, p.reference AS reference, p.title AS title, p.status AS status, p.created_at AS created_at,
                   (SELECT count(*)::int FROM app.project_services s WHERE s.project_id = p.id) AS service_count
            FROM app.projects p WHERE p.client_id = {userId} ORDER BY p.created_at DESC
            """).ToListAsync(ct);

        db.Add(NewEvent(userId, "DATA_EXPORTED", "SUCCESS", null, null));
        await db.SaveChangesAsync(ct);
        var profile = new ExportedProfile(user.Id, user.FullName, user.Email, user.EmailConfirmed, user.MobileE164, user.MobileConfirmed, user.PreferredLanguage, user.Status, user.CreatedAt, user.LastSignInAt, roles);
        return Result.Success(new PersonalDataExport(clock.GetUtcNow(), profile, new ExportedSignIn(user.PasswordHash is not null, logins), consents, events, projects));
    }
}
