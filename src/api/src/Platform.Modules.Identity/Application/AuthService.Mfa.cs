using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Platform.Modules.Identity.Domain;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

/// <summary>Admin second factor by email code (FR-08). The first factor is proven; tokens come only after the code.</summary>
public sealed partial class AuthService
{
    private static readonly Error InvalidMfaToken = new("unauthenticated", "The sign-in attempt is not valid or has expired. Sign in again.");

    /// <summary>Creates and emails the challenge. Saves the caller's pending changes in the same transaction.</summary>
    private async Task<Result<MfaChallenge>> StartMfaAsync(AppUser user, string firstFactor, string clientType, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            logger.LogError("Admin {UserId} has no email address: the second factor cannot be sent", user.Id);
            return Result.Failure<MfaChallenge>(new Error("mfa_unavailable", "This account has no email address for the second factor. Contact another administrator."));
        }

        var now = clock.GetUtcNow();
        await db.Set<OtpRequest>().Where(r => r.UserId == user.Id && r.Purpose == "MFA" && r.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ConsumedAt, now), ct);
        var (challenge, code) = await AddMfaRowAsync(user, firstFactor, clientType, now, ct);
        await db.SaveChangesAsync(ct);
        await SendMfaCodeAsync(user, code, ct);
        return Result.Success(challenge);
    }

    private async Task<(MfaChallenge Challenge, string Code)> AddMfaRowAsync(AppUser user, string firstFactor, string clientType, DateTimeOffset now, CancellationToken ct)
    {
        var maxAttempts = (await securitySettings.GetAsync(ct)).WrongTriesPerCode;   // p11: fixed for this code when it is created
        var o = authOptions.Value;
        var id = Guid.NewGuid();
        var code = NewCode();
        db.Add(new OtpRequest
        {
            Id = id,
            UserId = user.Id,
            Purpose = "MFA",
            Channel = "EMAIL",
            Destination = user.Email!,
            CodeHash = actionTokens.HashOtp(id, code),
            MaxAttempts = (short)maxAttempts,
            ExpiresAt = now.AddMinutes(o.MfaMinutes),
            CreatedAt = now,
            FirstFactor = firstFactor,
            ClientType = clientType,
        });
        return (new MfaChallenge(id.ToString("N"), "email", MaskEmail(user.Email!), o.MfaMinutes * 60, o.OtpResendGapSeconds), code);
    }

    private async Task SendMfaCodeAsync(AppUser user, string code, CancellationToken ct)
    {
        var minutes = authOptions.Value.MfaMinutes.ToString(CultureInfo.InvariantCulture);
        var (subject, body) = user.PreferredLanguage == "AR"
            ? ("رمز التحقق لتسجيل الدخول", $"مرحباً {user.FullName}،\n\nرمز التحقق الثاني: {code}\nصالح لمدة {minutes} دقائق. إذا لم تحاول تسجيل الدخول فغيّر كلمة المرور فوراً.")
            : ("Your sign-in code", $"Hello {user.FullName},\n\nYour second-step code: {code}\nValid for {minutes} minutes. If this was not you, change your password now.");
        try
        {
            await email.SendAsync(new EmailMessage(user.Email!, "admin-mfa", user.PreferredLanguage, subject, body, new Dictionary<string, string> { ["code"] = code }), ct);
        }
#pragma warning disable CA1031 // the admin can ask for the code again
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Sending the second-factor email failed");
        }
    }

    /// <summary>Sends a new code (60 s apart, 10 per day). Only the email channel exists: <c>sms</c> returns 422 <c>channel_not_supported</c>.</summary>
    public async Task<Result<MfaChallenge>> SendMfaAsync(MfaSendBody request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(request.Channel ?? "email", "email", StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<MfaChallenge>(new Error("channel_not_supported", "Only the email channel is available for the second factor."));
        }

        var now = clock.GetUtcNow();
        var row = await FindMfaRowAsync(request.MfaToken, ct);
        if (row is null || row.ConsumedAt is not null || row.CreatedAt < now.AddHours(-1))
        {
            return Result.Failure<MfaChallenge>(InvalidMfaToken);
        }

        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == row.UserId, ct);
        if (user is null || user.Status != UserStatus.Active)
        {
            return Result.Failure<MfaChallenge>(InvalidMfaToken);
        }

        if (await locks.CheckAsync(user, ct) is { } sendLocked)
        {
            return Result.Failure<MfaChallenge>(sendLocked);   // the mfa token proves the password: the lock may be shown
        }

        var o = authOptions.Value;
        var sentToday = await db.Set<OtpRequest>().AsNoTracking().CountAsync(r => r.UserId == row.UserId && r.Purpose == "MFA" && r.CreatedAt > now.AddDays(-1), ct);
        if (row.CreatedAt > now.AddSeconds(-o.OtpResendGapSeconds) || sentToday >= o.OtpPerDay * 2)
        {
            return Result.Failure<MfaChallenge>(new Error("rate_limited", "Wait a moment before asking for another code."));
        }

        await db.Set<OtpRequest>().Where(r => r.UserId == user.Id && r.Purpose == "MFA" && r.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ConsumedAt, now), ct);
        var (challenge, code) = await AddMfaRowAsync(user, row.FirstFactor ?? "pwd", row.ClientType ?? "WEB", now, ct);
        await db.SaveChangesAsync(ct);
        await SendMfaCodeAsync(user, code, ct);
        return Result.Success(challenge);
    }

    /// <summary>Checks the second-factor code and issues the tokens with <c>amr</c> = first factor + <c>mfa</c>.</summary>
    public async Task<Result<SignInOutcome>> VerifyMfaAsync(MfaVerifyBody request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Code is not { Length: 6 } code || !code.All(char.IsAsciiDigit))
        {
            return Result.Failure<SignInOutcome>(new Error("validation_failed", "A 6-digit code is required.", new Dictionary<string, string[]> { ["code"] = ["invalid"] }));
        }

        var now = clock.GetUtcNow();
        var row = await FindMfaRowAsync(request.MfaToken, ct);
        if (row is null || row.ConsumedAt is not null || row.ExpiresAt <= now)
        {
            return Result.Failure<SignInOutcome>(row is null ? InvalidMfaToken : InvalidCode);
        }

        var lockCandidate = await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == row.UserId && u.Status == UserStatus.Active, ct);
        if (lockCandidate is not null && await locks.CheckAsync(lockCandidate, ct) is { } verifyLocked)
        {
            _ = actionTokens.HashOtp(row.Id, code);
            return Result.Failure<SignInOutcome>(verifyLocked);   // the mfa token proves the password: the lock may be shown
        }

        if (row.Attempts >= row.MaxAttempts)
        {
            _ = actionTokens.HashOtp(row.Id, code);
            return Result.Failure<SignInOutcome>(OtpAttemptsExceeded);   // locked: even the right code is refused; ask for a new one
        }

        if (!CryptographicOperations.FixedTimeEquals(actionTokens.HashOtp(row.Id, code), row.CodeHash))
        {
            var wrongTry = await RegisterWrongOtpTryAsync(row.Id, ct);   // atomic, same counter as the SMS codes
            var exhausted = wrongTry.Exhausted;
            db.Add(NewEvent(row.UserId, "MFA_FAILED", "FAILURE", exhausted ? "mfa_bad_code_locked" : "bad_code", "MFA_EMAIL"));
            await db.SaveChangesAsync(ct);
            await locks.CodeFailedAsync(row.UserId, wrongTry, ct);   // p11 t4: a code that failed completely counts once (an admin is only ever locked temporarily and never as the last admin)
            return Result.Failure<SignInOutcome>(exhausted ? OtpAttemptsExceeded : InvalidCode);
        }

        var consumed = await db.Set<OtpRequest>().Where(r => r.Id == row.Id && r.ConsumedAt == null).ExecuteUpdateAsync(s => s.SetProperty(r => r.ConsumedAt, now), ct);
        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.Id == row.UserId, ct);
        if (consumed > 0 && user is { Status: UserStatus.Deactivated })
        {
            return Result.Failure<SignInOutcome>(Deactivated);
        }

        if (consumed == 0 || user is null || user.Status != UserStatus.Active || !await IsAdminAsync(user.Id, ct))
        {
            return Result.Failure<SignInOutcome>(InvalidMfaToken);
        }

        var firstFactor = row.FirstFactor ?? "pwd";
        var clientType = row.ClientType ?? "WEB";
        user.LastSignInAt = now;
        var tokens = await IssueAsync(user, clientType, Guid.NewGuid(), [firstFactor, "mfa"], ct);
        db.Add(NewEvent(user.Id, "MFA_SUCCEEDED", "SUCCESS", null, "MFA_EMAIL"));
        db.Add(NewEvent(user.Id, "SIGN_IN_SUCCEEDED", "SUCCESS", null, MethodFor(firstFactor)));
        await db.SaveChangesAsync(ct);
        return Result.Success(new SignInOutcome(tokens, null, clientType));
    }

    private async Task<OtpRequest?> FindMfaRowAsync(string? mfaToken, CancellationToken ct)
        => Guid.TryParseExact(mfaToken?.Trim(), "N", out var id)
            ? await db.Set<OtpRequest>().AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.Purpose == "MFA", ct)
            : null;

    private static string MethodFor(string amr) => amr switch { "otp" => "OTP", "google" => "GOOGLE", "apple" => "APPLE", _ => "PASSWORD" };

    private static string MaskEmail(string address)
    {
        var at = address.IndexOf('@', StringComparison.Ordinal);
        return at <= 1 ? address : address[0] + new string('•', Math.Min(at - 1, 6)) + address[at..];
    }
}
