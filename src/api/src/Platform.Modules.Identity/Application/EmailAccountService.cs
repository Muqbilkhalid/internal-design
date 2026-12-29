using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Globalization;
using System.Security.Cryptography;
using Platform.Modules.Identity.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

/// <summary>Email verification (link token or 6-digit code), resend, forgot and reset password (FR-01, FR-07).</summary>
public sealed class EmailAccountService(
    AppDbContext db,
    ActionTokenService tokens,
    IEmailSender email,
    IPasswordHasher<AppUser> hasher,
    IOptions<AuthOptions> options,
    TimeProvider clock,
    ISecuritySettings securitySettings,
    ILogger<EmailAccountService> logger)
{
    /// <summary>Same answer as the SMS codes: the last wrong try and every later try (even the right code) say 400 <c>otp_attempts_exceeded</c>.</summary>
    internal static readonly Error AttemptsExceeded = new("otp_attempts_exceeded", "Too many wrong attempts – request a new code");

    private static readonly Error InvalidCode = new("invalid_or_expired_code", "The code or link is not valid or has expired.");
    private static readonly Error InvalidReset = new("invalid_or_expired_token", "The reset link is not valid or has expired.");

    private readonly AuthOptions _options = options.Value;

    /// <summary>Adds the verification token for a just-created (unsaved) user. Call <see cref="SendVerificationAsync"/> after the save.</summary>
    public async Task<ActionTokenService.Issued> AddVerificationAsync(Guid userId, CancellationToken ct)
        => tokens.Add(userId, ActionPurposes.EmailVerification, TimeSpan.FromHours(_options.EmailVerificationHours), withCode: true,
            maxAttempts: (await securitySettings.GetAsync(ct)).WrongTriesPerCode);   // fixed per code: a later settings change does not touch codes already sent

    /// <summary>Sends the verification email. A sender failure is logged and never fails the request (the user can resend).</summary>
    public async Task SendVerificationAsync(AppUser user, ActionTokenService.Issued issued, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(issued);
        var link = $"{_options.WebBaseUrl.TrimEnd('/')}/auth/verify-email?token={issued.Token}";
        var (subject, body) = EmailTemplates.Verification(user.PreferredLanguage, user.FullName, issued.Code!, link, _options.EmailVerificationHours);
        await TrySendAsync(new EmailMessage(user.Email!, "email-verification", user.PreferredLanguage, subject, body,
            new Dictionary<string, string> { ["code"] = issued.Code!, ["token"] = issued.Token, ["link"] = link }), ct);
    }

    /// <summary>Verifies the email; returns the account and whether the 6-digit code (not the link) was used.</summary>
    public async Task<Result<VerifiedEmail>> VerifyEmailAsync(VerifyEmailRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        UserActionToken? token;
        var byCode = false;
        if (!string.IsNullOrWhiteSpace(request.Token))
        {
            token = await tokens.FindByTokenAsync(request.Token.Trim(), ActionPurposes.EmailVerification, ct);
            if (token is null || !tokens.IsUsable(token))
            {
                return Result.Failure<VerifiedEmail>(InvalidCode);
            }
        }
        else if (!string.IsNullOrWhiteSpace(request.Email) && request.Code is { Length: 6 } code && code.All(char.IsAsciiDigit))
        {
            var normalized = request.Email.Trim().ToUpperInvariant();
            var userId = await db.Set<AppUser>().AsNoTracking().Where(u => u.NormalizedEmail == normalized).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
            token = userId is { } id ? await tokens.FindLatestOpenWithCodeAsync(id, ActionPurposes.EmailVerification, ct) : null;
            if (token is null)
            {
                _ = tokens.HashCode(userId ?? Guid.Empty, code);   // same work for unknown accounts
                return Result.Failure<VerifiedEmail>(InvalidCode);
            }

            if (token.Attempts >= token.MaxAttempts)
            {
                _ = tokens.HashCode(token.UserId, code);   // same work as a real check
                return Result.Failure<VerifiedEmail>(AttemptsExceeded);   // locked: even the right code is refused
            }

            if (!CryptographicOperations.FixedTimeEquals(tokens.HashCode(token.UserId, code), token.CodeHash!))
            {
                var exhausted = await RegisterWrongTryAsync(token.Id, ct);
                // p11 t4: a code that fails completely (exhausted) is where the failed-codes-in-a-row counter of the user goes up.
                db.Add(NewEvent(token.UserId, "EMAIL_VERIFICATION_FAILED", "FAILURE", exhausted ? "email_verify_bad_code_locked" : "bad_code", null));
                await db.SaveChangesAsync(ct);
                return Result.Failure<VerifiedEmail>(exhausted ? AttemptsExceeded : InvalidCode);
            }

            byCode = true;
        }
        else
        {
            return Result.Failure<VerifiedEmail>(new Error("validation_failed", "Send a token, or an email with a 6-digit code.",
                new Dictionary<string, string[]> { ["token"] = ["required"], ["code"] = ["required"] }));
        }

        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == token.UserId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure<VerifiedEmail>(InvalidCode);
        }

        token.ConsumedAt = now;
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            db.Add(NewEvent(user.Id, "EMAIL_VERIFIED", "SUCCESS", null, null));
        }

        await db.SaveChangesAsync(ct);
        await tokens.InvalidateOpenAsync(user.Id, ActionPurposes.EmailVerification, ct);
        return Result.Success(new VerifiedEmail(user, byCode));
    }

    /// <summary>
    /// Counts one wrong try. The update only succeeds while tries are left, so parallel wrong tries cannot buy extra attempts.
    /// Returns true when this try used up the last attempt (or none was left).
    /// </summary>
    private async Task<bool> RegisterWrongTryAsync(Guid tokenId, CancellationToken ct)
    {
        var rows = await db.Set<UserActionToken>().Where(t => t.Id == tokenId && t.Attempts < t.MaxAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Attempts, t => (short)(t.Attempts + 1)), ct);
        if (rows == 0)
        {
            return true;
        }

        return await db.Set<UserActionToken>().AsNoTracking().Where(t => t.Id == tokenId).Select(t => t.Attempts >= t.MaxAttempts).FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// p8 M7: corrects the email of an unverified sign-up. The caller already proved the password (AuthService). Old codes
    /// die, a new code goes to the new address, and the change is audited (no addresses in the audit row).
    /// </summary>
    public async Task ChangeUnverifiedEmailAsync(AppUser user, string newEmail, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        user.Email = newEmail;
        user.NormalizedEmail = newEmail.ToUpperInvariant();
        user.EmailConfirmed = false;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        await tokens.InvalidateOpenAsync(user.Id, ActionPurposes.EmailVerification, ct);
        var issued = await AddVerificationAsync(user.Id, ct);
        db.Add(NewEvent(user.Id, "EMAIL_VERIFICATION_REQUESTED", "SUCCESS", "email_changed", null));
        await db.SaveChangesAsync(ct);
        await SendVerificationAsync(user, issued, ct);
    }

    /// <summary>p8 M7 rule 5: tells the account owner that a Google/Apple sign-in was added (sign-in, auto-link or profile).</summary>
    public async Task SendLoginAddedAsync(AppUser user, string provider, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (string.IsNullOrWhiteSpace(user.Email) || !user.EmailConfirmed)
        {
            return;
        }

        var (subject, body) = EmailTemplates.LoginAdded(user.PreferredLanguage, user.FullName, provider, clock.GetUtcNow());
        await TrySendAsync(new EmailMessage(user.Email, "login-added", user.PreferredLanguage, subject, body,
            new Dictionary<string, string> { ["provider"] = provider }), ct);
    }

    /// <summary>Always succeeds from the caller's view (no account enumeration). Sends only for an unverified account that is not throttled.</summary>
    public async Task ResendVerificationAsync(EmailOnlyRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await FindActiveByEmailAsync(request.Email, ct);
        if (user is null || user.EmailConfirmed || await tokens.IsThrottledAsync(user.Id, ActionPurposes.EmailVerification, ct))
        {
            return;
        }

        await tokens.InvalidateOpenAsync(user.Id, ActionPurposes.EmailVerification, ct);
        var issued = await AddVerificationAsync(user.Id, ct);
        db.Add(NewEvent(user.Id, "EMAIL_VERIFICATION_REQUESTED", "SUCCESS", null, null));
        await db.SaveChangesAsync(ct);
        await SendVerificationAsync(user, issued, ct);
    }

    /// <summary>Always succeeds from the caller's view. Accounts without a password (OTP/Google only) get a link too, so they can set one.</summary>
    public async Task ForgotPasswordAsync(EmailOnlyRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await FindActiveByEmailAsync(request.Email, ct);
        if (user is null || await tokens.IsThrottledAsync(user.Id, ActionPurposes.PasswordReset, ct))
        {
            return;
        }

        await tokens.InvalidateOpenAsync(user.Id, ActionPurposes.PasswordReset, ct);
        var issued = tokens.Add(user.Id, ActionPurposes.PasswordReset, TimeSpan.FromMinutes(_options.PasswordResetMinutes), withCode: false);
        db.Add(NewEvent(user.Id, "PASSWORD_RESET_REQUESTED", "SUCCESS", null, "PASSWORD"));
        await db.SaveChangesAsync(ct);
        var link = $"{_options.WebBaseUrl.TrimEnd('/')}/auth/reset-password?token={issued.Token}";
        var (subject, body) = EmailTemplates.PasswordReset(user.PreferredLanguage, user.FullName, link, _options.PasswordResetMinutes);
        await TrySendAsync(new EmailMessage(user.Email!, "password-reset", user.PreferredLanguage, subject, body,
            new Dictionary<string, string> { ["token"] = issued.Token, ["link"] = link }), ct);
    }

    public async Task<Result> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return Result.Failure(new Error("validation_failed", "A reset token is required.", new Dictionary<string, string[]> { ["token"] = ["required"] }));
        }

        var problems = PasswordRules.Check(request.NewPassword);
        if (problems.Count > 0)
        {
            return Result.Failure(new Error("validation_failed", "The new password is not acceptable.", new Dictionary<string, string[]> { ["newPassword"] = [.. problems] }));
        }

        var token = await tokens.FindByTokenAsync(request.Token.Trim(), ActionPurposes.PasswordReset, ct);
        if (token is null || !tokens.IsUsable(token))
        {
            return Result.Failure(InvalidReset);
        }

        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == token.UserId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure(InvalidReset);
        }

        var now = clock.GetUtcNow();
        token.ConsumedAt = now;
        user.PasswordHash = hasher.HashPassword(user, request.NewPassword!);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        user.EmailConfirmed = true;   // the link proves the owner reads this mailbox
        db.Add(NewEvent(user.Id, "PASSWORD_RESET_COMPLETED", "SUCCESS", null, "PASSWORD"));
        await db.SaveChangesAsync(ct);

        // A reset ends every session: all refresh-token families of the account are revoked.
        await db.Set<RefreshToken>().Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.RevokedReason, "PASSWORD_CHANGED"), ct);
        await tokens.InvalidateOpenAsync(user.Id, ActionPurposes.PasswordReset, ct);
        return Result.Success();
    }

    private async Task<AppUser?> FindActiveByEmailAsync(string? emailAddress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(emailAddress))
        {
            return null;
        }

        var normalized = emailAddress.Trim().ToUpperInvariant();
        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);
        return user is { Status: UserStatus.Active } ? user : null;
    }

    private async Task TrySendAsync(EmailMessage message, CancellationToken ct)
    {
        try
        {
            await email.SendAsync(message, ct);
        }
#pragma warning disable CA1031 // a failing sender must not fail the account flow
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Sending the {Template} email failed", message.Template);
        }
    }

    private SecurityEvent NewEvent(Guid? userId, string type, string outcome, string? reason, string? method)
        => new()
        {
            Id = Guid.CreateVersion7(),
            OccurredAt = clock.GetUtcNow(),
            EventType = type,
            Outcome = outcome,
            UserId = userId,
            Method = method,
            FailureReason = reason,
        };
}

/// <summary>A verified email: the account and whether the 6-digit code (true) or the link (false) was used.</summary>
public sealed record VerifiedEmail(AppUser User, bool ByCode);

/// <summary>Email texts in Arabic and English (the Arabic labels are drafts until the client approves them).</summary>
internal static class EmailTemplates
{
    public static (string Subject, string Body) LoginAdded(string language, string name, string provider, DateTimeOffset at)
    {
        var name2 = provider == ExternalProviders.Apple ? "Apple" : "Google";
        var when = at.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
        return language == "AR"
            ? ($"تمت إضافة تسجيل الدخول عبر {name2} إلى حسابك في مسار",
                $"مرحباً {name}،\n\nتمت إضافة تسجيل الدخول عبر {name2} إلى حسابك في مسار ({when}).\n\nإذا لم تقم بذلك فغيّر كلمة المرور وأزل هذه الطريقة من صفحة الحساب، أو تواصل مع فريق المنصة.")
            : ($"{name2} sign-in was added to your Masar account",
                $"Hello {name},\n\n{name2} sign-in was added to your Masar account ({when}).\n\nIf this was not you, change your password and remove this method from your account page, or contact the platform team.");
    }

    public static (string Subject, string Body) Verification(string language, string name, string code, string link, int hours)
        => language == "AR"
            ? ("تأكيد بريدك الإلكتروني",
                $"مرحباً {name}،\n\nرمز التأكيد: {code}\nأو افتح الرابط: {link}\n\nصالح لمدة {hours.ToString(CultureInfo.InvariantCulture)} ساعة. إذا لم تنشئ حساباً فتجاهل هذه الرسالة.")
            : ("Verify your email",
                $"Hello {name},\n\nYour verification code: {code}\nOr open this link: {link}\n\nValid for {hours.ToString(CultureInfo.InvariantCulture)} hours. If you did not create an account, ignore this email.");

    public static (string Subject, string Body) PasswordReset(string language, string name, string link, int minutes)
        => language == "AR"
            ? ("إعادة تعيين كلمة المرور",
                $"مرحباً {name}،\n\nلإعادة تعيين كلمة المرور افتح الرابط: {link}\n\nصالح لمدة {minutes.ToString(CultureInfo.InvariantCulture)} دقيقة. إذا لم تطلب ذلك فتجاهل هذه الرسالة.")
            : ("Reset your password",
                $"Hello {name},\n\nTo reset your password open this link: {link}\n\nValid for {minutes.ToString(CultureInfo.InvariantCulture)} minutes. If you did not ask for this, ignore this email.");
}
