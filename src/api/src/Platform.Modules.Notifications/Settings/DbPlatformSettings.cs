using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Platform.Modules.Notifications.Senders;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Settings;

/// <summary>
/// p11 (CR-2/CR-3): SMS and code-security settings from the <c>platform_settings</c> row, cached in memory. A singleton (the Msegat typed
/// client is one), so every database read opens its own scope. The row is created on the first read from the configuration (so staging keeps
/// code length 4, the "Pin Code is: {code}" texts and sender auth-mseg); after that the database wins and the configuration is only a fallback.
/// <see cref="Invalidate"/> (called after an update) makes the next read reload; a short expiry covers a second instance. A database failure or a
/// bad row never fails a send: it logs and falls back to the configuration / safe defaults.
/// </summary>
public sealed class DbPlatformSettings(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<DbPlatformSettings> logger, TimeProvider? clock = null)
    : ISmsSettings, ISecuritySettings, ISettingsCache
{
    /// <summary>How long a loaded row is trusted without an explicit <see cref="Invalidate"/> (another API instance may have changed it).</summary>
    public static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(60);

    /// <summary>A failed load is retried after this long (the fallback is served meanwhile).</summary>
    public static readonly TimeSpan FailureRetry = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile Loaded? _loaded;
    private int _generation;

    private sealed record Loaded(SmsSettingsSnapshot Sms, SecuritySettingsSnapshot Security, DateTimeOffset ExpiresAt, int Generation);

    public void Invalidate() => Interlocked.Increment(ref _generation);

    async Task<SmsSettingsSnapshot> ISmsSettings.GetAsync(CancellationToken cancellationToken) => (await LoadAsync(cancellationToken)).Sms;

    async Task<SecuritySettingsSnapshot> ISecuritySettings.GetAsync(CancellationToken cancellationToken) => (await LoadAsync(cancellationToken)).Security;

    private async Task<Loaded> LoadAsync(CancellationToken ct)
    {
        var current = _loaded;
        if (current is not null && current.Generation == Volatile.Read(ref _generation) && current.ExpiresAt > _clock.GetUtcNow())
            return current;
        await _gate.WaitAsync(ct);
        try
        {
            current = _loaded;
            var generation = Volatile.Read(ref _generation);
            if (current is not null && current.Generation == generation && current.ExpiresAt > _clock.GetUtcNow())
                return current;
            var fresh = await ReadAsync(generation, ct);
            _loaded = fresh;
            return fresh;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Loaded> ReadAsync(int generation, CancellationToken ct)
    {
        var fallbackSms = SettingsRules.NormalizeSms(ConfigSmsSettings.Read(configuration));
        var fallbackSecurity = SecuritySettingsSnapshot.Defaults with { WrongTriesPerCode = fallbackSms.OtpMaxAttempts };
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.Set<PlatformSettings>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == PlatformSettings.SingletonId, ct);
            if (row is null)
            {
                await SeedAsync(db, fallbackSms, ct);
                row = await db.Set<PlatformSettings>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == PlatformSettings.SingletonId, ct);
            }

            if (row is null)
                return Fallback("the settings row is missing");
            var problems = SettingsRules.Validate(row);
            if (problems.Count > 0)
                return Fallback("the settings row is invalid: " + string.Join(", ", problems));
            return new Loaded(
                new SmsSettingsSnapshot(row.SmsProvider, row.SmsSenderName, row.OtpTemplateAr, row.OtpTemplateEn, row.OtpCodeLength, row.WrongTriesPerCode),
                new SecuritySettingsSnapshot(row.WrongTriesPerCode, row.FailedCodesBeforeLock, row.LockMinutes, row.SupportEmail),
                _clock.GetUtcNow() + CacheLifetime,
                generation);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Fallback("the settings could not be read: " + ex.GetType().Name);
        }

        Loaded Fallback(string why)
        {
            logger.LogError("Platform settings: {Why}; using the configuration and safe defaults until the next retry.", why);   // names only, no values
            return new Loaded(fallbackSms, fallbackSecurity, _clock.GetUtcNow() + FailureRetry, generation);
        }
    }

    /// <summary>First read: the row is created from the configuration (ON CONFLICT DO NOTHING, so two instances starting together are fine).</summary>
    private async Task SeedAsync(AppDbContext db, SmsSettingsSnapshot seed, CancellationToken ct)
    {
        var provider = string.Equals(seed.Provider, "Msegat", StringComparison.OrdinalIgnoreCase) ? "Msegat" : "Dev";
        var now = _clock.GetUtcNow();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO app.platform_settings
                (id, sms_provider, sms_sender_name, otp_template_ar, otp_template_en, otp_code_length, wrong_tries_per_code,
                 failed_codes_before_lock, lock_minutes, support_email, updated_at)
            VALUES (1, {provider}, {seed.SenderName}, {seed.OtpTemplateAr}, {seed.OtpTemplateEn}, {seed.OtpCodeLength}, {seed.OtpMaxAttempts},
                    {SecuritySettingsSnapshot.DefaultFailedCodesBeforeLock}, {SecuritySettingsSnapshot.DefaultLockMinutes}, {SecuritySettingsSnapshot.DefaultSupportEmail}, {now})
            ON CONFLICT (id) DO NOTHING
            """, ct);
        logger.LogInformation("Platform settings row created from the configuration (code length {CodeLength}).", seed.OtpCodeLength);
    }
}

/// <summary>The value rules shared by the table CHECK constraints, the read path and (t2) the admin update.</summary>
public static class SettingsRules
{
    public const int MaxSenderLength = 30;
    public const int MaxTemplateLength = 500;
    public const int MaxEmailLength = 254;

    public static IReadOnlyList<string> Validate(PlatformSettings r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var p = new List<string>();
        if (r.SmsProvider is not ("Msegat" or "Dev")) p.Add("sms_provider");
        if (r.SmsSenderName is null || r.SmsSenderName.Length > MaxSenderLength) p.Add("sms_sender_name");
        if (!TemplateOk(r.OtpTemplateAr)) p.Add("otp_template_ar");
        if (!TemplateOk(r.OtpTemplateEn)) p.Add("otp_template_en");
        if (r.OtpCodeLength is < SmsSettingsSnapshot.MinCodeLength or > SmsSettingsSnapshot.MaxCodeLength) p.Add("otp_code_length");
        if (r.WrongTriesPerCode is < SmsSettingsSnapshot.MinMaxAttempts or > SmsSettingsSnapshot.MaxMaxAttempts) p.Add("wrong_tries_per_code");
        if (r.FailedCodesBeforeLock is < SecuritySettingsSnapshot.MinFailedCodesBeforeLock or > SecuritySettingsSnapshot.MaxFailedCodesBeforeLock) p.Add("failed_codes_before_lock");
        if (r.LockMinutes is < SecuritySettingsSnapshot.MinLockMinutes or > SecuritySettingsSnapshot.MaxLockMinutes) p.Add("lock_minutes");
        if (string.IsNullOrWhiteSpace(r.SupportEmail) || r.SupportEmail.Length > MaxEmailLength || !r.SupportEmail.Contains('@', StringComparison.Ordinal)) p.Add("support_email");
        return p;
    }

    private static bool TemplateOk(string? t) => !string.IsNullOrWhiteSpace(t) && t.Length <= MaxTemplateLength && t.Contains("{code}", StringComparison.Ordinal);

    /// <summary>Replaces every value that breaks a rule with its safe default (used for the configuration fallback and the first seed).</summary>
    public static SmsSettingsSnapshot NormalizeSms(SmsSettingsSnapshot s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return s with
        {
            Provider = string.Equals(s.Provider, "Msegat", StringComparison.OrdinalIgnoreCase) ? "Msegat" : "Dev",
            SenderName = s.SenderName is { Length: <= MaxSenderLength } ? s.SenderName : "",
            OtpTemplateAr = TemplateOk(s.OtpTemplateAr) ? s.OtpTemplateAr : SmsTemplates.DefaultOtpAr,
            OtpTemplateEn = TemplateOk(s.OtpTemplateEn) ? s.OtpTemplateEn : SmsTemplates.DefaultOtpEn,
            OtpCodeLength = s.OtpCodeLength is >= SmsSettingsSnapshot.MinCodeLength and <= SmsSettingsSnapshot.MaxCodeLength ? s.OtpCodeLength : 6,
            OtpMaxAttempts = s.OtpMaxAttempts is >= SmsSettingsSnapshot.MinMaxAttempts and <= SmsSettingsSnapshot.MaxMaxAttempts ? s.OtpMaxAttempts : SmsSettingsSnapshot.DefaultMaxAttempts,
        };
    }
}
