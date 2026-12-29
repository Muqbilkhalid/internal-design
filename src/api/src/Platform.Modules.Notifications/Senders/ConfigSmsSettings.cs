using System.Globalization;
using Microsoft.Extensions.Configuration;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Senders;

/// <summary>
/// SMS settings read from configuration on every call (so a reloaded configuration is seen at once). Keys: <c>Senders:Sms:Provider</c>,
/// <c>Senders:Sms:Msegat:Sender</c>, <c>Sms:OtpCodeLength</c> (default 6), <c>Sms:Templates:Otp:AR</c> / <c>:EN</c>. p11 (CR-2) replaces it with a database-backed one.
/// </summary>
public sealed class ConfigSmsSettings(IConfiguration configuration) : ISmsSettings
{
    public const string CodeLengthSetting = "Sms:OtpCodeLength";
    public const string MaxAttemptsSetting = "Sms:OtpMaxAttempts";
    public const string TemplateArSetting = "Sms:Templates:Otp:AR";
    public const string TemplateEnSetting = "Sms:Templates:Otp:EN";
    public const string SenderSetting = "Senders:Sms:Msegat:Sender";

    public Task<SmsSettingsSnapshot> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Read(configuration));

    public static SmsSettingsSnapshot Read(IConfiguration c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var length = int.TryParse(c[CodeLengthSetting], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 6;
        return new SmsSettingsSnapshot(
            c[MsegatOptions.ProviderSetting]?.Trim() ?? "",
            c[SenderSetting]?.Trim() ?? "",
            string.IsNullOrWhiteSpace(c[TemplateArSetting]) ? SmsTemplates.DefaultOtpAr : c[TemplateArSetting]!,
            string.IsNullOrWhiteSpace(c[TemplateEnSetting]) ? SmsTemplates.DefaultOtpEn : c[TemplateEnSetting]!,
            length,
            int.TryParse(c[MaxAttemptsSetting], NumberStyles.None, CultureInfo.InvariantCulture, out var attempts) ? attempts : SmsSettingsSnapshot.DefaultMaxAttempts);
    }

    /// <summary>Names (never values) of the settings that are wrong.</summary>
    public static IReadOnlyList<string> Validate(IConfiguration c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var problems = new List<string>();
        var raw = c[CodeLengthSetting];
        if (!string.IsNullOrWhiteSpace(raw)
            && !(int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= SmsSettingsSnapshot.MinCodeLength and <= SmsSettingsSnapshot.MaxCodeLength))
            problems.Add($"{CodeLengthSetting} must be a whole number from {SmsSettingsSnapshot.MinCodeLength} to {SmsSettingsSnapshot.MaxCodeLength}");
        var rawAttempts = c[MaxAttemptsSetting];
        if (!string.IsNullOrWhiteSpace(rawAttempts)
            && !(int.TryParse(rawAttempts, NumberStyles.None, CultureInfo.InvariantCulture, out var a) && a is >= SmsSettingsSnapshot.MinMaxAttempts and <= SmsSettingsSnapshot.MaxMaxAttempts))
            problems.Add($"{MaxAttemptsSetting} must be a whole number from {SmsSettingsSnapshot.MinMaxAttempts} to {SmsSettingsSnapshot.MaxMaxAttempts}");
        foreach (var key in new[] { TemplateArSetting, TemplateEnSetting })
            if (!string.IsNullOrWhiteSpace(c[key]) && !c[key]!.Contains("{code}", StringComparison.Ordinal))
                problems.Add($"{key} must contain {{code}}");
        return problems;
    }
}
