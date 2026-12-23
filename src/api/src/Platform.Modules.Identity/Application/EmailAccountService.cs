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
    ILogger<EmailAccountService> logger)
{
    private static readonly Error InvalidCode = new("invalid_or_expired_code", "The code or link is not valid or has expired.");
    private static readonly Error InvalidReset = new("invalid_or_expired_token", "The reset link is not valid or has expired.");

    private readonly AuthOptions _options = options.Value;

    /// <summary>Adds the verification token for a just-created (unsaved) user. Call <see cref="SendVerificationAsync"/> after the save.</summary>
    public ActionTokenService.Issued AddVerification(Guid userId)
        => tokens.Add(userId, ActionPurposes.EmailVerification, TimeSpan.FromHours(_options.EmailVerificationHours), withCode: true);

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

    public async Task<Result> VerifyEmailAsync(VerifyEmailRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        UserActionToken? token;
        if (!string.IsNullOrWhiteSpace(request.Token))
        {
            token = await tokens.FindByTokenAsync(request.Token.Trim(), ActionPurposes.EmailVerification, ct);
            if (token is null || !tokens.IsUsable(token))
            {
                return Result.Failure(InvalidCode);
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
                return Result.Failure(InvalidCode);
            }

            if (token.Attempts >= _options.CodeMaxAttempts)
            {
                return Result.Failure(InvalidCode);
            }

            if (!CryptographicOperations.FixedTimeEquals(tokens.HashCode(token.UserId, code), token.CodeHash!))
            {
                token.Attempts++;
                db.Add(NewEvent(token.UserId, "EMAIL_VERIFICATION_FAILED", "FAILURE", "bad_code", null));
                await db.SaveChangesAsync(ct);
                return Result.Failure(InvalidCode);
            }
        }
        else
        {
            return Result.Failure(new Error("validation_failed", "Send a token, or an email with a 6-digit code.",
                new Dictionary<string, string[]> { ["token"] = ["required"], ["code"] = ["required"] }));
        }

        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == token.UserId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure(InvalidCode);
        }

        token.ConsumedAt = now;
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            db.Add(NewEvent(user.Id, "EMAIL_VERIFIED", "SUCCESS", null, null));
        }

        await db.SaveChangesAsync(ct);
        await tokens.InvalidateOpenAsync(user.Id, ActionPurposes.EmailVerification, ct);
        return Result.Success();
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
        var issued = AddVerification(user.Id);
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

/// <summary>Email texts in Arabic and English (the Arabic labels are drafts until the client approves them).</summary>
internal static class EmailTemplates
{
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
