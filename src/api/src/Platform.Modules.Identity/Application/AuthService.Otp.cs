using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Platform.Modules.Identity.Domain;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Application;

/// <summary>Mobile number + one-time code sign-in and sign-up (FR-02), and the shared sign-up helpers.</summary>
public sealed partial class AuthService
{
    private static readonly Error InvalidCode = new("invalid_or_expired_code", "The code is not valid or has expired.");

    /// <summary>
    /// Sends a 6-digit code by SMS. The answer is the same for known, unknown and blocked numbers (no enumeration).
    /// One code per number per 60 s and 5 per day; a new code replaces the older ones.
    /// </summary>
    public async Task<Result<OtpRequestedResponse>> RequestOtpAsync(OtpRequestBody request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var mobile = SaudiMobile.Normalize(request.Mobile);
        if (mobile is null)
        {
            return Result.Failure<OtpRequestedResponse>(new Error("validation_failed", "Enter a Saudi mobile number (05XXXXXXXX or +9665XXXXXXXX).",
                new Dictionary<string, string[]> { ["mobile"] = ["invalid_saudi_mobile"] }));
        }

        var o = authOptions.Value;
        var now = clock.GetUtcNow();
        var recent = await db.Set<OtpRequest>().AsNoTracking()
            .Where(r => r.Destination == mobile && r.Purpose == "SIGN_IN" && r.CreatedAt > now.AddDays(-1))
            .Select(r => r.CreatedAt).ToListAsync(ct);
        if (recent.Count >= o.OtpPerDay || recent.Any(c => c > now.AddSeconds(-o.OtpResendGapSeconds)))
        {
            db.Add(NewEvent(null, "OTP_RATE_LIMITED", "FAILURE", "resend_limit", "OTP"));
            await db.SaveChangesAsync(ct);
            return Result.Failure<OtpRequestedResponse>(new Error("rate_limited", "Wait a moment before asking for another code."));
        }

        var user = await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.MobileE164 == mobile, ct);
        var language = NormalizeLanguage(request.Language ?? user?.PreferredLanguage);
        await db.Set<OtpRequest>()
            .Where(r => r.Destination == mobile && r.Purpose == "SIGN_IN" && r.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ConsumedAt, now), ct);

        var smsConfig = await smsSettings.GetAsync(ct);   // per request: length and texts can change without a restart
        var response = new OtpRequestedResponse(o.OtpMinutes * 60, o.OtpResendGapSeconds, smsConfig.OtpCodeLength);
        // p11 (CR-3): a locked number behaves like an inactive one here (nothing is sent, same answer: the request cannot be used to probe for
        // accounts); the lock is shown at verify, see VerifyOtpAsync.
        var inactive = user is not null && (user.Status != UserStatus.Active || user.LockedUntil > now);
        var id = Guid.NewGuid();
        // An inactive user gets a row too (nothing is sent, and the stored hash is of a random 256-bit value nobody knows, so no code
        // can ever match): wrong tries lock and the daily cap counts exactly as for an active or unknown number (t9, no enumeration).
        var code = inactive ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) : NewDigits(smsConfig.OtpCodeLength);
        db.Add(new OtpRequest
        {
            Id = id,
            UserId = user?.Id,
            Purpose = "SIGN_IN",
            Channel = "SMS",
            Destination = mobile,
            CodeHash = actionTokens.HashOtp(id, code),
            MaxAttempts = (short)smsConfig.OtpMaxAttempts,   // from the database settings (wrong tries per code, default 3), fixed for this code
            ExpiresAt = now.AddMinutes(o.OtpMinutes),
            CreatedAt = now,
        });
        db.Add(NewEvent(user?.Id, "OTP_REQUESTED", "SUCCESS", inactive ? "inactive_no_send" : null, "OTP"));
        await db.SaveChangesAsync(ct);
        if (inactive)
        {
            return Result.Success(response);   // same answer, nothing sent
        }

        var text = SmsTemplates.Render(smsConfig.OtpTemplate(language), code, o.OtpMinutes);
        try
        {
            await sms.SendAsync(new SmsMessage(mobile, "otp-sign-in", language, text, new Dictionary<string, string> { ["code"] = code }), ct);
        }
#pragma warning disable CA1031 // a failing SMS provider must not reveal whether the number exists
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Sending the sign-in SMS failed");
        }

        return Result.Success(response);
    }

    /// <summary>
    /// Checks the code (5 wrong tries kill it, it works once) and signs the number in. A number that belongs to a
    /// user signs that user in (a freelancer or admin too, FR-06); an unknown number creates a Client (BR-01).
    /// </summary>
    public async Task<Result<SignInOutcome>> VerifyOtpAsync(OtpVerifyBody request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var mobile = SaudiMobile.Normalize(request.Mobile);
        if (mobile is null || request.Code is not { Length: >= SmsSettingsSnapshot.MinCodeLength and <= SmsSettingsSnapshot.MaxCodeLength } code || !code.All(char.IsAsciiDigit))
        {
            // The length is not checked against the current setting: it may have changed since the code was sent; the hash decides.
            return Result.Failure<SignInOutcome>(new Error("validation_failed", "A Saudi mobile number and the 4-8 digit code from the SMS are required.",
                new Dictionary<string, string[]> { ["mobile"] = ["invalid_saudi_mobile"], ["code"] = ["invalid"] }));
        }

        var now = clock.GetUtcNow();
        // p11 (CR-3): an account locked after too many wrong codes answers account_locked (with lockedUntil and the support email) on every try.
        // Decision: no first factor exists before the code, and phone numbers are not secret in this product (any number can sign up with a code), so
        // the lock is shown here; the request above stays silent. An expired lock is lifted by this check.
        var lockCandidate = await db.Set<AppUser>().AsNoTracking().FirstOrDefaultAsync(u => u.MobileE164 == mobile && u.Status == UserStatus.Active, ct);
        if (lockCandidate is not null && await locks.CheckAsync(lockCandidate, ct) is { } accountLocked)
        {
            _ = actionTokens.HashOtp(Guid.Empty, code);
            return Result.Failure<SignInOutcome>(accountLocked);
        }

        var otp = await db.Set<OtpRequest>().AsNoTracking()
            .Where(r => r.Destination == mobile && r.Purpose == "SIGN_IN" && r.ConsumedAt == null && r.ExpiresAt > now)
            .OrderByDescending(r => r.CreatedAt).FirstOrDefaultAsync(ct);
        if (otp is null)
        {
            _ = actionTokens.HashOtp(Guid.Empty, code);
            return Result.Failure<SignInOutcome>(InvalidCode);
        }

        if (otp.Attempts >= otp.MaxAttempts)
        {
            // Locked: even the right code is refused; the user must request a new code.
            _ = actionTokens.HashOtp(otp.Id, code);
            return Result.Failure<SignInOutcome>(OtpAttemptsExceeded);
        }

        if (!CryptographicOperations.FixedTimeEquals(actionTokens.HashOtp(otp.Id, code), otp.CodeHash))
        {
            var wrongTry = await RegisterWrongOtpTryAsync(otp.Id, ct);
            var exhausted = wrongTry.Exhausted;
            db.Add(NewEvent(otp.UserId, "OTP_FAILED", "FAILURE", exhausted ? "bad_code_locked" : "bad_code", "OTP"));
            await db.SaveChangesAsync(ct);
            await locks.CodeFailedAsync(otp.UserId, wrongTry, ct);   // p11 t4: this try failed the code completely: counts once for the user (null user = no account, nothing to lock)
            return Result.Failure<SignInOutcome>(exhausted ? OtpAttemptsExceeded : InvalidCode);
        }

        var user = await db.Set<AppUser>().FirstOrDefaultAsync(u => u.MobileE164 == mobile, ct);
        if (user is null)
        {
            var errors = ConsentErrors(request.AcceptTerms, request.AcceptPrivacy, request.TermsVersion, request.PrivacyVersion);
            if (errors is not null)
            {
                return Result.Failure<SignInOutcome>(new Error("validation_failed", "Accept the terms and the privacy policy to create the account.", errors));
            }
        }

        // The code works once even when two requests race.
        var consumed = await db.Set<OtpRequest>().Where(r => r.Id == otp.Id && r.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ConsumedAt, now), ct);
        if (consumed == 0)
        {
            return Result.Failure<SignInOutcome>(InvalidCode);
        }

        var clientType = ClientType(request.ClientType);
        if (user is null)
        {
            var language = NormalizeLanguage(request.PreferredLanguage);
            user = NewClient(request.FullName, null, false, mobile, language, now);
            user.MobileConfirmed = true;
            AddConsents(user.Id, request.AcceptTerms, request.AcceptPrivacy, request.TermsVersion!, request.PrivacyVersion!, request.MarketingOptIn, language, clientType, now);
        }
        else
        {
            if (user.Status != UserStatus.Active)
            {
                await RecordAsync(user.Id, "SIGN_IN_FAILED", "FAILURE", "deactivated", ct, method: "OTP");
                return Result.Failure<SignInOutcome>(user.Status == UserStatus.Deactivated ? Deactivated : Unauthenticated);
            }

            user.MobileConfirmed = true;   // the code proves the owner holds this number
        }

        db.Add(NewEvent(user.Id, "OTP_VERIFIED", "SUCCESS", null, "OTP"));
        try
        {
            return await CompleteFirstFactorAsync(user, clientType, "otp", "OTP", ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure<SignInOutcome>(InvalidCode);
        }
    }

    internal static readonly Error OtpAttemptsExceeded = new("otp_attempts_exceeded", "Too many wrong attempts – request a new code");

    /// <summary>
    /// Counts one wrong try. The update only succeeds while tries are left, so two parallel wrong tries cannot buy extra attempts.
    /// Returns true when this try used up the last attempt (or none was left).
    /// </summary>
    private Task<CodeLockService.WrongTry> RegisterWrongOtpTryAsync(Guid otpId, CancellationToken ct)
        => locks.CountWrongTryAsync(CodeLockService.CodeTable.OtpRequest, otpId, ct);   // UPDATE … RETURNING: exactly one try completes a code

    /// <summary>Email codes (verify email, MFA) stay 6 digits.</summary>
    private static string NewCode() => NewDigits(6);

    /// <summary>A random code of the given length (4-8), zero-padded.</summary>
    private static string NewDigits(int length)
        => RandomNumberGenerator.GetInt32(0, (int)Math.Pow(10, length)).ToString("D" + length.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static string NormalizeLanguage(string? language) => string.Equals(language, "EN", StringComparison.OrdinalIgnoreCase) ? "EN" : "AR";

    private static Dictionary<string, string[]>? ConsentErrors(bool terms, bool privacy, string? termsVersion, string? privacyVersion)
    {
        var errors = new Dictionary<string, string[]>();
        if (!terms)
        {
            errors["acceptTerms"] = ["required"];
        }

        if (!privacy)
        {
            errors["acceptPrivacy"] = ["required"];
        }

        if (string.IsNullOrWhiteSpace(termsVersion) || termsVersion.Length > 20)
        {
            errors["termsVersion"] = ["required"];
        }

        if (string.IsNullOrWhiteSpace(privacyVersion) || privacyVersion.Length > 20)
        {
            errors["privacyVersion"] = ["required"];
        }

        return errors.Count == 0 ? null : errors;
    }

    /// <summary>Adds (unsaved) a Client user with the CLIENT grant. Mobile and Google/Apple sign-ups have no password.</summary>
    private AppUser NewClient(string? fullName, string? emailAddress, bool emailConfirmed, string? mobile, string language, DateTimeOffset now)
    {
        var id = Guid.CreateVersion7();
        var name = fullName?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            name = emailAddress is { Length: > 0 } ? emailAddress[..emailAddress.IndexOf('@', StringComparison.Ordinal)] : (language == "AR" ? "عميل" : "Client");
        }

        var user = new AppUser
        {
            Id = id,
            UserName = id.ToString(),
            NormalizedUserName = id.ToString().ToUpperInvariant(),
            FullName = name.Length > 200 ? name[..200] : name,
            Email = emailAddress,
            NormalizedEmail = emailAddress?.ToUpperInvariant(),
            EmailConfirmed = emailConfirmed,
            MobileE164 = mobile,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            PreferredLanguage = language,
            CreatedAt = now,
        };
        db.Add(user);
        db.Add(new RoleGrant { Id = Guid.CreateVersion7(), UserId = id, Role = "CLIENT", GrantedAt = now });
        return user;
    }

    private void AddConsents(Guid userId, bool terms, bool privacy, string termsVersion, string privacyVersion, bool marketing, string language, string channel, DateTimeOffset now)
    {
        if (terms)
        {
            db.Add(new Consent { Id = Guid.CreateVersion7(), UserId = userId, DocumentType = "TERMS", DocumentVersion = termsVersion, Language = language, Channel = channel, AcceptedAt = now });
        }

        if (privacy)
        {
            db.Add(new Consent { Id = Guid.CreateVersion7(), UserId = userId, DocumentType = "PRIVACY", DocumentVersion = privacyVersion, Language = language, Channel = channel, AcceptedAt = now });
        }

        if (marketing)
        {
            db.Add(new Consent { Id = Guid.CreateVersion7(), UserId = userId, DocumentType = "MARKETING", DocumentVersion = privacyVersion, Language = language, Channel = channel, AcceptedAt = now });
        }
    }
}
