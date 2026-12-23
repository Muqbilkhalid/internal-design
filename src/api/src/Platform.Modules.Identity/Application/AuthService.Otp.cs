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

        var response = new OtpRequestedResponse(o.OtpMinutes * 60, o.OtpResendGapSeconds);
        if (user is not null && user.Status != UserStatus.Active)
        {
            return Result.Success(response);   // same answer, nothing sent
        }

        var id = Guid.NewGuid();
        var code = NewCode();
        db.Add(new OtpRequest
        {
            Id = id,
            UserId = user?.Id,
            Purpose = "SIGN_IN",
            Channel = "SMS",
            Destination = mobile,
            CodeHash = actionTokens.HashOtp(id, code),
            MaxAttempts = (short)o.OtpMaxAttempts,
            ExpiresAt = now.AddMinutes(o.OtpMinutes),
            CreatedAt = now,
        });
        db.Add(NewEvent(user?.Id, "OTP_REQUESTED", "SUCCESS", null, "OTP"));
        await db.SaveChangesAsync(ct);

        var text = language == "AR"
            ? $"رمز التحقق: {code}. صالح لمدة {o.OtpMinutes.ToString(CultureInfo.InvariantCulture)} دقائق. لا تشاركه مع أحد."
            : $"Your verification code is {code}. Valid for {o.OtpMinutes.ToString(CultureInfo.InvariantCulture)} minutes. Do not share it.";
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
        if (mobile is null || request.Code is not { Length: 6 } code || !code.All(char.IsAsciiDigit))
        {
            return Result.Failure<SignInOutcome>(new Error("validation_failed", "A Saudi mobile number and a 6-digit code are required.",
                new Dictionary<string, string[]> { ["mobile"] = ["invalid_saudi_mobile"], ["code"] = ["invalid"] }));
        }

        var now = clock.GetUtcNow();
        var otp = await db.Set<OtpRequest>().AsNoTracking()
            .Where(r => r.Destination == mobile && r.Purpose == "SIGN_IN" && r.ConsumedAt == null && r.ExpiresAt > now)
            .OrderByDescending(r => r.CreatedAt).FirstOrDefaultAsync(ct);
        if (otp is null || otp.Attempts >= otp.MaxAttempts)
        {
            _ = actionTokens.HashOtp(Guid.Empty, code);
            return Result.Failure<SignInOutcome>(InvalidCode);
        }

        if (!CryptographicOperations.FixedTimeEquals(actionTokens.HashOtp(otp.Id, code), otp.CodeHash))
        {
            await db.Set<OtpRequest>().Where(r => r.Id == otp.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Attempts, r => (short)(r.Attempts + 1)), ct);
            db.Add(NewEvent(otp.UserId, "OTP_FAILED", "FAILURE", "bad_code", "OTP"));
            await db.SaveChangesAsync(ct);
            return Result.Failure<SignInOutcome>(InvalidCode);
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

    private static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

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
