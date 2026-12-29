using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Platform.Modules.Notifications.Settings;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.UnitTests;

public sealed class PlatformSettingsUnitTests
{
    private static IConfiguration Cfg(params (string Key, string? Value)[] items)
        => new ConfigurationBuilder().AddInMemoryCollection(items.ToDictionary(i => i.Key, i => i.Value)).Build();

    private static PlatformSettings Good() => new()
    {
        SmsProvider = "Msegat", SmsSenderName = "Masar", OtpTemplateAr = "رمز {code}", OtpTemplateEn = "Code {code}",
        OtpCodeLength = 6, WrongTriesPerCode = 3, FailedCodesBeforeLock = 3, LockMinutes = 1440, SupportEmail = "support@masar-tech.io",
    };

    private sealed class ThrowingScopes : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new InvalidOperationException("database down");
    }

    [Fact]
    public void A_good_row_has_no_problems() => Assert.Empty(SettingsRules.Validate(Good()));

    [Theory]
    [InlineData("OtpCodeLength", "otp_code_length", 3)]
    [InlineData("OtpCodeLength", "otp_code_length", 9)]
    [InlineData("WrongTriesPerCode", "wrong_tries_per_code", 0)]
    [InlineData("FailedCodesBeforeLock", "failed_codes_before_lock", 11)]
    [InlineData("LockMinutes", "lock_minutes", 0)]
    [InlineData("LockMinutes", "lock_minutes", 43201)]
    public void Numbers_out_of_range_are_reported(string property, string column, int value)
    {
        var row = Good();
        typeof(PlatformSettings).GetProperty(property)!.SetValue(row, value);
        Assert.Equal([column], SettingsRules.Validate(row));
    }

    [Fact]
    public void Templates_without_the_code_placeholder_and_unknown_providers_are_reported()
    {
        var row = Good();
        row.OtpTemplateEn = "no placeholder";
        row.SmsProvider = "Twilio";
        var problems = SettingsRules.Validate(row);
        Assert.Contains("otp_template_en", problems);
        Assert.Contains("sms_provider", problems);
    }

    [Fact]
    public async Task A_database_failure_falls_back_to_the_configuration_and_never_throws()
    {
        var settings = new DbPlatformSettings(new ThrowingScopes(), Cfg(("Sms:OtpCodeLength", "4"), ("Senders:Sms:Msegat:Sender", "auth-mseg")), NullLogger<DbPlatformSettings>.Instance);
        var sms = await ((ISmsSettings)settings).GetAsync(CancellationToken.None);
        Assert.Equal(4, sms.OtpCodeLength);
        Assert.Equal("auth-mseg", sms.SenderName);
        Assert.Equal(SecuritySettingsSnapshot.Defaults, await ((ISecuritySettings)settings).GetAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_bad_configuration_falls_back_to_safe_defaults()
    {
        var settings = new DbPlatformSettings(new ThrowingScopes(), Cfg(("Sms:OtpCodeLength", "99"), ("Sms:Templates:Otp:EN", "oops"), ("Sms:OtpMaxAttempts", "0")), NullLogger<DbPlatformSettings>.Instance);
        var sms = await ((ISmsSettings)settings).GetAsync(CancellationToken.None);
        Assert.Equal(6, sms.OtpCodeLength);
        Assert.Equal(SmsTemplates.DefaultOtpEn, sms.OtpTemplateEn);
        Assert.Equal(3, sms.OtpMaxAttempts);
    }

    private static SmsSettingsSnapshot Sms(string provider = "Msegat", string sender = "Masar", int length = 6, string ar = "x {code}", string en = "y {code}")
        => new(provider, sender, ar, en, length);

    private static IConfiguration Real() => Cfg(("Senders:Sms:Provider", "Msegat"));

    [Fact]
    public void Production_accepts_good_effective_values() => Assert.Empty(ProductionStartupGuard.CheckEffectiveSms(Sms(), Real()));

    [Theory]
    [InlineData("auth-mseg", 6)]
    [InlineData("", 6)]
    [InlineData("Masar", 4)]
    [InlineData("Masar", 9)]
    public void Production_refuses_the_free_sender_an_empty_sender_and_short_codes(string sender, int length)
        => Assert.NotEmpty(ProductionStartupGuard.CheckEffectiveSms(Sms(sender: sender, length: length), Real()));

    [Fact]
    public void Production_refuses_the_free_test_text_and_a_dev_provider_row()
    {
        Assert.NotEmpty(ProductionStartupGuard.CheckEffectiveSms(Sms(en: "Pin Code is: {code}"), Real()));
        Assert.NotEmpty(ProductionStartupGuard.CheckEffectiveSms(Sms(provider: "Dev"), Real()));
    }

    [Fact]
    public void The_effective_check_is_skipped_when_the_configuration_provider_is_a_dev_one()
        => Assert.Empty(ProductionStartupGuard.CheckEffectiveSms(Sms(sender: "auth-mseg", length: 4), Cfg(("Senders:Sms:Provider", "Dev"))));   // Check() already refuses it
}
