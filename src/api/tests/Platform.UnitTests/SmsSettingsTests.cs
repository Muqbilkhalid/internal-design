using Microsoft.Extensions.Configuration;
using Platform.Modules.Notifications.Senders;
using Platform.SharedKernel;

namespace Platform.UnitTests;

public sealed class SmsSettingsTests
{
    private static IConfiguration Cfg(params (string Key, string? Value)[] values)
        => new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value)).Build();

    [Fact]
    public async Task Defaults_are_six_digits_and_the_built_in_texts()
    {
        var s = await new ConfigSmsSettings(Cfg()).GetAsync(CancellationToken.None);
        Assert.Equal(6, s.OtpCodeLength);
        Assert.Equal(SmsTemplates.DefaultOtpAr, s.OtpTemplate("AR"));
        Assert.Equal(SmsTemplates.DefaultOtpEn, s.OtpTemplate("EN"));
        Assert.Equal(SmsTemplates.DefaultOtpEn, s.OtpTemplate(null));
        Assert.Empty(ConfigSmsSettings.Validate(Cfg()));
    }

    [Fact]
    public async Task Configured_values_are_read_each_time()
    {
        var root = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Sms:OtpCodeLength"] = "4", ["Senders:Sms:Msegat:Sender"] = "a" }).Build();
        var settings = new ConfigSmsSettings(root);
        Assert.Equal(4, (await settings.GetAsync(CancellationToken.None)).OtpCodeLength);
        root["Sms:OtpCodeLength"] = "8";
        root["Senders:Sms:Msegat:Sender"] = "b";
        var again = await settings.GetAsync(CancellationToken.None);
        Assert.Equal(8, again.OtpCodeLength);
        Assert.Equal("b", again.SenderName);
    }

    [Theory]
    [InlineData("3")]
    [InlineData("9")]
    [InlineData("six")]
    [InlineData("-4")]
    public void A_length_outside_4_to_8_is_named(string length)
        => Assert.Contains(ConfigSmsSettings.Validate(Cfg(("Sms:OtpCodeLength", length))), p => p.StartsWith("Sms:OtpCodeLength", StringComparison.Ordinal));

    [Theory]
    [InlineData("4")]
    [InlineData("6")]
    [InlineData("8")]
    public void Length_4_6_8_is_valid(string length)
        => Assert.Empty(ConfigSmsSettings.Validate(Cfg(("Sms:OtpCodeLength", length))));

    [Theory]
    [InlineData("Sms:Templates:Otp:AR")]
    [InlineData("Sms:Templates:Otp:EN")]
    public void A_template_without_code_is_named(string key)
        => Assert.Contains(ConfigSmsSettings.Validate(Cfg((key, "hello"))), p => p.StartsWith(key, StringComparison.Ordinal));

    [Fact]
    public async Task Max_attempts_default_to_three_and_are_read_from_config()
    {
        Assert.Equal(3, (await new ConfigSmsSettings(Cfg()).GetAsync(CancellationToken.None)).OtpMaxAttempts);
        Assert.Equal(7, (await new ConfigSmsSettings(Cfg(("Sms:OtpMaxAttempts", "7"))).GetAsync(CancellationToken.None)).OtpMaxAttempts);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("11")]
    [InlineData("three")]
    [InlineData("-1")]
    public void Max_attempts_outside_1_to_10_is_named(string value)
        => Assert.Contains(ConfigSmsSettings.Validate(Cfg(("Sms:OtpMaxAttempts", value))), p => p.StartsWith("Sms:OtpMaxAttempts", StringComparison.Ordinal));

    [Theory]
    [InlineData("1")]
    [InlineData("3")]
    [InlineData("10")]
    public void Max_attempts_1_3_10_is_valid(string value)
        => Assert.Empty(ConfigSmsSettings.Validate(Cfg(("Sms:OtpMaxAttempts", value))));

    [Fact]
    public void Render_fills_code_and_optional_minutes()
    {
        Assert.Equal("Pin Code is: 4821", SmsTemplates.Render("Pin Code is: {code}", "4821", 5));
        Assert.Equal("رمز 12345678 لمدة 5", SmsTemplates.Render("رمز {code} لمدة {minutes}", "12345678", 5));
        Assert.Contains("0042", SmsTemplates.Render(SmsTemplates.DefaultOtpEn, "0042", 10));
        Assert.Contains("10", SmsTemplates.Render(SmsTemplates.DefaultOtpAr, "0042", 10));
    }
}
