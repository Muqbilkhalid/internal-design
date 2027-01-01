using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Platform.Modules.Identity.Application;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Notifications.Senders;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Settings;

/// <summary>Tells the settings service whether the process runs in Production (registered once by <c>Program.cs</c>; tests replace it).</summary>
public sealed record RuntimeMode(bool IsProduction, bool TestSenderOverride = false);

/// <summary>What the admin settings page shows (GET) — no credentials, only whether they are set.</summary>
public sealed record SmsSettingsView(
    string Provider,
    string SenderName,
    string OtpTemplateAr,
    string OtpTemplateEn,
    int OtpCodeLength,
    int WrongTriesPerCode,
    int FailedCodesBeforeLock,
    int LockMinutes,
    string SupportEmail,
    DateTimeOffset UpdatedAt,
    Guid? UpdatedBy,
    string? UpdatedByName,
    uint Version,
    bool CredentialsSet,
    decimal? Balance,
    string? BalanceError,
    bool ProductionMode,
    bool TestSenderOverride = false);

/// <summary>Full replace of the editable fields; <see cref="Version"/> is the value read by the GET (optimistic concurrency).</summary>
public sealed record SmsSettingsUpdate(
    string? Provider,
    string? SenderName,
    string? OtpTemplateAr,
    string? OtpTemplateEn,
    int? OtpCodeLength,
    int? WrongTriesPerCode,
    int? FailedCodesBeforeLock,
    int? LockMinutes,
    string? SupportEmail,
    uint? Version);

public sealed record SmsTestRequest(string? Phone, string? Language);

public sealed record SmsTestResult(string ToMasked, string Language, int CodeLength);

/// <summary>Per-admin limit on test SMS (default 5 per hour, <c>Sms:TestSendPerHour</c>): the number of sends is counted in memory (one API instance).</summary>
public sealed class SmsTestLimiter(TimeProvider clock)
{
    public static readonly TimeSpan Window = TimeSpan.FromHours(1);
    private readonly Dictionary<Guid, Queue<DateTimeOffset>> _sent = [];

    /// <summary>True (and counted) when the admin may send another test now.</summary>
    public bool TryAcquire(Guid admin, int perHour)
    {
        var now = clock.GetUtcNow();
        lock (_sent)
        {
            if (!_sent.TryGetValue(admin, out var q))
            {
                _sent[admin] = q = new Queue<DateTimeOffset>();
            }

            while (q.Count > 0 && q.Peek() <= now - Window)
            {
                q.Dequeue();
            }

            if (q.Count >= perHour)
            {
                return false;
            }

            q.Enqueue(now);
            return true;
        }
    }
}

/// <summary>
/// p11 (CR-2) admin API for <c>platform_settings</c>: read (with credentials-set flag and the provider balance), full replace with optimistic
/// concurrency, audit of the field diff, cache invalidation (applies at once, no restart), a note to every active admin, and a test SMS.
/// </summary>
public sealed class SmsSettingsAdminService(
    AppDbContext db,
    IAuditLog audit,
    ISettingsCache cache,
    ISmsSettings smsSettings,
    ISmsSender sender,
    IEmailSender email,
    IConfiguration configuration,
    IServiceProvider services,
    RuntimeMode mode,
    SmsTestLimiter limiter,
    TimeProvider clock,
    ILogger<SmsSettingsAdminService> logger)
{
    public const string TestTemplate = "sms-settings-test";
    public const string FreeTestSender = "auth-mseg";
    public const string FreeTestText = "Pin Code is: {code}";
    public const int DefaultTestsPerHour = 5;
    public static readonly TimeSpan BalanceTimeout = TimeSpan.FromSeconds(4);

    /// <summary>Fixed entity id of the single settings row in the audit log.</summary>
    public static readonly Guid AuditEntityId = new("00000000-0000-0000-0000-000000000011");

    private static readonly string[] SupportedProviders = ["Msegat", "Dev"];

    // ------------------------------------------------------------------ read

    public async Task<Result<SmsSettingsView>> GetAsync(CancellationToken ct)
    {
        var row = await LoadRowAsync(false, ct);
        if (row is null)
        {
            return Result.Failure<SmsSettingsView>(new Error("internal_error", "The settings could not be read."));
        }

        var (balance, balanceError) = await ReadBalanceAsync(ct);
        return Result.Success(await ToViewAsync(row, balance, balanceError, ct));
    }

    private async Task<PlatformSettings?> LoadRowAsync(bool track, CancellationToken ct)
    {
        _ = await smsSettings.GetAsync(ct);   // creates the row from the configuration on first use
        var query = track ? db.Set<PlatformSettings>() : db.Set<PlatformSettings>().AsNoTracking();
        return await query.FirstOrDefaultAsync(x => x.Id == PlatformSettings.SingletonId, ct);
    }

    private async Task<SmsSettingsView> ToViewAsync(PlatformSettings r, decimal? balance, string? balanceError, CancellationToken ct)
    {
        string? name = null;
        if (r.UpdatedBy is { } by)
        {
            name = await db.Set<AppUser>().AsNoTracking().Where(u => u.Id == by).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        }

        var credentials = !string.IsNullOrWhiteSpace(configuration["Senders:Sms:Msegat:UserName"]) && !string.IsNullOrWhiteSpace(configuration["Senders:Sms:Msegat:ApiKey"]);
        return new SmsSettingsView(r.SmsProvider, r.SmsSenderName, r.OtpTemplateAr, r.OtpTemplateEn, r.OtpCodeLength, r.WrongTriesPerCode,
            r.FailedCodesBeforeLock, r.LockMinutes, r.SupportEmail, r.UpdatedAt, r.UpdatedBy, name, r.Version, credentials, balance, balanceError, mode.IsProduction, mode.TestSenderOverride);
    }

    private async Task<(decimal? Balance, string? Error)> ReadBalanceAsync(CancellationToken ct)
    {
        var provider = services.GetService<ISmsBalanceProvider>();
        if (provider is null)
        {
            return (null, "not_configured");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(BalanceTimeout);
        try
        {
            return (await provider.GetBalanceAsync(timeout.Token), null);
        }
        catch (SmsSendException ex)
        {
            return (null, Snake(ex.Reason.ToString()));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, "timeout");
        }
#pragma warning disable CA1031 // the page must load even when the provider is down
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogWarning("Reading the SMS balance failed ({Type})", ex.GetType().Name);
            return (null, "unavailable");
        }
    }

    // ------------------------------------------------------------------ update

    public async Task<Result<SmsSettingsView>> UpdateAsync(CurrentUser actor, SmsSettingsUpdate request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);
        var errors = Validate(request, mode.IsProduction, mode.TestSenderOverride);
        if (errors.Count > 0)
        {
            return Result.Failure<SmsSettingsView>(new Error("validation_failed", "Some settings are not valid.", errors));
        }

        var row = await LoadRowAsync(true, ct);
        if (row is null)
        {
            return Result.Failure<SmsSettingsView>(new Error("internal_error", "The settings could not be read."));
        }

        var before = Snapshot(row);
        db.Entry(row).Property(x => x.Version).OriginalValue = request.Version!.Value;   // stale version => DbUpdateConcurrencyException
        row.SmsProvider = request.Provider!.Trim();
        row.SmsSenderName = request.SenderName!.Trim();
        row.OtpTemplateAr = request.OtpTemplateAr!;
        row.OtpTemplateEn = request.OtpTemplateEn!;
        row.OtpCodeLength = request.OtpCodeLength!.Value;
        row.WrongTriesPerCode = request.WrongTriesPerCode!.Value;
        row.FailedCodesBeforeLock = request.FailedCodesBeforeLock!.Value;
        row.LockMinutes = request.LockMinutes!.Value;
        row.SupportEmail = request.SupportEmail!.Trim();
        var after = Snapshot(row);
        var changed = after.Where(kv => !Equals(kv.Value, before[kv.Key])).Select(kv => kv.Key).ToList();
        if (changed.Count == 0)
        {
            db.Entry(row).State = EntityState.Unchanged;   // nothing to write: not even a version bump
            return Result.Success(await ToViewAsync(row, null, null, ct));
        }

        row.UpdatedAt = clock.GetUtcNow();
        row.UpdatedBy = actor.Id;
        audit.Record(actor, new AuditEntry("SMS_SETTINGS_UPDATED", AuditEntityTypes.PlatformSettings, AuditEntityId,
            Before: changed.ToDictionary(k => k, k => before[k]), After: changed.ToDictionary(k => k, k => after[k])));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<SmsSettingsView>(new Error("concurrency_conflict", "The settings were changed by someone else. Reload and try again."));
        }

        cache.Invalidate();   // applies at once: the next OTP request reads the new values
        await NotifyAdminsAsync(actor, changed, ct);
        var (balance, balanceError) = await ReadBalanceAsync(ct);
        return Result.Success(await ToViewAsync(row, balance, balanceError, ct));
    }

    private static Dictionary<string, object?> Snapshot(PlatformSettings r) => new()
    {
        ["provider"] = r.SmsProvider,
        ["senderName"] = r.SmsSenderName,
        ["otpTemplateAr"] = r.OtpTemplateAr,
        ["otpTemplateEn"] = r.OtpTemplateEn,
        ["otpCodeLength"] = r.OtpCodeLength,
        ["wrongTriesPerCode"] = r.WrongTriesPerCode,
        ["failedCodesBeforeLock"] = r.FailedCodesBeforeLock,
        ["lockMinutes"] = r.LockMinutes,
        ["supportEmail"] = r.SupportEmail,
    };

    /// <summary>
    /// Field errors (camelCase field => rule codes the web translates): required, too_long, must_contain_code, out_of_range, invalid_value,
    /// invalid_email, not_allowed_in_production. A missing or empty <c>version</c> is <c>required</c>.
    /// </summary>
    public static Dictionary<string, string[]> Validate(SmsSettingsUpdate r, bool production, bool testSenderOverride = false)
    {
        ArgumentNullException.ThrowIfNull(r);
        var e = new Dictionary<string, string[]>();
        if (r.Version is null) e["version"] = ["required"];

        if (string.IsNullOrWhiteSpace(r.Provider)) e["provider"] = ["required"];
        else if (!SupportedProviders.Contains(r.Provider.Trim(), StringComparer.Ordinal)) e["provider"] = ["invalid_value"];
        else if (production && r.Provider.Trim() == "Dev") e["provider"] = ["not_allowed_in_production"];

        if (r.SenderName is null) e["senderName"] = ["required"];
        else if (r.SenderName.Trim().Length > SettingsRules.MaxSenderLength) e["senderName"] = ["too_long"];
        else if (production && (r.SenderName.Trim().Length == 0 || !testSenderOverride && r.SenderName.Trim().Equals(FreeTestSender, StringComparison.OrdinalIgnoreCase))) e["senderName"] = [r.SenderName.Trim().Length == 0 ? "required" : "not_allowed_in_production"];

        Template("otpTemplateAr", r.OtpTemplateAr);
        Template("otpTemplateEn", r.OtpTemplateEn);

        Range("otpCodeLength", r.OtpCodeLength, SmsSettingsSnapshot.MinCodeLength, SmsSettingsSnapshot.MaxCodeLength);
        if (production && !testSenderOverride && r.OtpCodeLength is < 6 and >= SmsSettingsSnapshot.MinCodeLength) e["otpCodeLength"] = ["not_allowed_in_production"];
        Range("wrongTriesPerCode", r.WrongTriesPerCode, SmsSettingsSnapshot.MinMaxAttempts, SmsSettingsSnapshot.MaxMaxAttempts);
        Range("failedCodesBeforeLock", r.FailedCodesBeforeLock, SecuritySettingsSnapshot.MinFailedCodesBeforeLock, SecuritySettingsSnapshot.MaxFailedCodesBeforeLock);
        Range("lockMinutes", r.LockMinutes, SecuritySettingsSnapshot.MinLockMinutes, SecuritySettingsSnapshot.MaxLockMinutes);

        var mail = r.SupportEmail?.Trim();
        if (string.IsNullOrEmpty(mail)) e["supportEmail"] = ["required"];
        else if (mail.Length > SettingsRules.MaxEmailLength) e["supportEmail"] = ["too_long"];
        else if (!Regex.IsMatch(mail, @"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))) e["supportEmail"] = ["invalid_email"];
        return e;

        void Template(string field, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) e[field] = ["required"];
            else if (value.Length > SettingsRules.MaxTemplateLength) e[field] = ["too_long"];
            else if (!value.Contains("{code}", StringComparison.Ordinal)) e[field] = ["must_contain_code"];
            else if (production && !testSenderOverride && value.Trim().Equals(FreeTestText, StringComparison.OrdinalIgnoreCase)) e[field] = ["not_allowed_in_production"];
        }

        void Range(string field, int? value, int min, int max)
        {
            if (value is null) e[field] = ["required"];
            else if (value < min || value > max) e[field] = ["out_of_range"];
        }
    }

    private async Task NotifyAdminsAsync(CurrentUser actor, IReadOnlyList<string> changed, CancellationToken ct)
    {
        try
        {
            var admins = await db.Set<AppUser>().AsNoTracking()
                .Where(u => u.Status == UserStatus.Active && u.Email != null
                    && db.Set<RoleGrant>().Any(g => g.UserId == u.Id && g.Role == "ADMIN" && g.RevokedAt == null))
                .Select(u => new { u.Email, u.PreferredLanguage, u.Id })
                .ToListAsync(ct);
            var by = await db.Set<AppUser>().AsNoTracking().Where(u => u.Id == actor.Id).Select(u => u.FullName).FirstOrDefaultAsync(ct) ?? "";
            var fields = string.Join(", ", changed);
            foreach (var admin in admins)
            {
                var ar = string.Equals(admin.PreferredLanguage, "AR", StringComparison.OrdinalIgnoreCase);
                var subject = ar ? "تم تغيير إعدادات الرسائل والأمان" : "SMS and security settings were changed";
                var body = ar
                    ? $"قام {by} بتغيير الإعدادات التالية: {fields}. إن لم يكن هذا متوقعاً فراجع سجل التدقيق."
                    : $"{by} changed these settings: {fields}. If this was not expected, check the audit log.";
                try
                {
                    await email.SendAsync(new EmailMessage(admin.Email!, "sms-settings-changed", ar ? "AR" : "EN", subject, body,
                        new Dictionary<string, string> { ["fields"] = fields }), ct);
                }
#pragma warning disable CA1031 // a failing email must not undo the saved change
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    logger.LogError(ex, "Could not email an admin about the settings change");
                }
            }
        }
#pragma warning disable CA1031
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Could not list the admins to notify about the settings change");
        }
    }

    // ------------------------------------------------------------------ test send

    /// <summary>Sends one SMS with the current template (a dummy code) to the given Saudi mobile number. 5 per admin per hour.</summary>
    public async Task<Result<SmsTestResult>> SendTestAsync(CurrentUser actor, SmsTestRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);
        var mobile = SaudiMobile.Normalize(request.Phone);
        if (mobile is null)
        {
            return Result.Failure<SmsTestResult>(new Error("validation_failed", "Enter a Saudi mobile number (05XXXXXXXX or +9665XXXXXXXX).",
                new Dictionary<string, string[]> { ["phone"] = ["invalid_saudi_mobile"] }));
        }

        var language = string.Equals(request.Language, "AR", StringComparison.OrdinalIgnoreCase) ? "AR" : "EN";
        var perHour = int.TryParse(configuration["Sms:TestSendPerHour"], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : DefaultTestsPerHour;
        if (!limiter.TryAcquire(actor.Id, perHour))
        {
            return Result.Failure<SmsTestResult>(new Error("rate_limited", "Too many test messages. Try again later."));
        }

        var current = await smsSettings.GetAsync(ct);
        var code = "1234567890"[..current.OtpCodeLength];
        var text = SmsTemplates.Render(current.OtpTemplate(language), code, 5);
        var masked = Mask(mobile);
        try
        {
            await sender.SendAsync(new SmsMessage(mobile, TestTemplate, language, text, new Dictionary<string, string> { ["code"] = code }), ct);
        }
        catch (SmsSendException ex)
        {
            logger.LogWarning("Settings test SMS to {To} failed: {Reason}", masked, ex.Reason);
            audit.Record(actor, new AuditEntry("SMS_TEST_FAILED", AuditEntityTypes.PlatformSettings, AuditEntityId, After: new { numberMasked = masked, reason = Snake(ex.Reason.ToString()) }));
            await db.SaveChangesAsync(CancellationToken.None);
            return Result.Failure<SmsTestResult>(new Error("sms_test_failed", "The test SMS could not be sent.",
                new Dictionary<string, string[]> { ["reason"] = [Snake(ex.Reason.ToString())] }));
        }

        audit.Record(actor, new AuditEntry("SMS_TEST_SENT", AuditEntityTypes.PlatformSettings, AuditEntityId, After: new { numberMasked = masked, language }));
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Settings test SMS sent to {To}", masked);
        return Result.Success(new SmsTestResult(masked, language, current.OtpCodeLength));
    }

    /// <summary>"+966512345678" becomes "+9665****5678".</summary>
    public static string Mask(string e164) => e164.Length <= 8 ? "****" : e164[..5] + new string('*', e164.Length - 9) + e164[^4..];

    private static string Snake(string pascal) => Regex.Replace(pascal, "(?<!^)([A-Z])", "_$1", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)).ToLowerInvariant();
}
