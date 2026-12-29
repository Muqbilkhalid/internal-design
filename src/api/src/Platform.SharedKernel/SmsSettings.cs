namespace Platform.SharedKernel;

/// <summary>
/// One snapshot of the SMS settings. Read it once per send or per code request (never keep it in a singleton): p11 (CR-2)
/// moves the values to the database and an admin page, changeable without a restart.
/// </summary>
public sealed record SmsSettingsSnapshot(string Provider, string SenderName, string OtpTemplateAr, string OtpTemplateEn, int OtpCodeLength, int OtpMaxAttempts = SmsSettingsSnapshot.DefaultMaxAttempts)
{
    /// <summary>Wrong tries allowed per SMS code (client rule 2026-12-29). p11 (CR-2) makes it a field on the settings page.</summary>
    public const int DefaultMaxAttempts = 3;
    public const int MinMaxAttempts = 1;
    public const int MaxMaxAttempts = 10;
    public const int MinCodeLength = 4;
    public const int MaxCodeLength = 8;

    /// <summary>The OTP text template for the language (AR, anything else is English).</summary>
    public string OtpTemplate(string? language)
        => string.Equals(language, "AR", StringComparison.OrdinalIgnoreCase) ? OtpTemplateAr : OtpTemplateEn;
}

public interface ISmsSettings
{
    Task<SmsSettingsSnapshot> GetAsync(CancellationToken cancellationToken);
}

public static class SmsTemplates
{
    public const string DefaultOtpAr = "رمز التحقق: {code}. صالح لمدة {minutes} دقائق. لا تشاركه مع أحد.";
    public const string DefaultOtpEn = "Your verification code is {code}. Valid for {minutes} minutes. Do not share it.";

    /// <summary>Replaces {code} and {minutes} (a template may leave {minutes} out).</summary>
    public static string Render(string template, string code, int minutes)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template
            .Replace("{code}", code, StringComparison.Ordinal)
            .Replace("{minutes}", minutes.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
