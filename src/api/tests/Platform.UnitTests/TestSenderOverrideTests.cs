using Microsoft.Extensions.Configuration;
using Platform.Modules.Notifications.Settings;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.UnitTests;

/// <summary>CR-5 (p13): <c>Sms:AllowFreeTestSenderInProduction</c> relaxes ONLY the free-test sender rules in Production.</summary>
public class TestSenderOverrideTests
{
    private static Dictionary<string, string?> Api(bool? over, string sender = "auth-mseg", string length = "4", string? text = "Pin Code is: {code}")
    {
        var v = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=x;Database=x;Maximum Pool Size=20",
            ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.5",
            ["Jwt:PrivateKey"] = "k",
            ["Auth:CodePepper"] = "p",
            ["DataProtection:KeysPath"] = "/x",
            ["Uploads:SigningKey"] = new string('k', 32),
            ["Scanner:Provider"] = "ClamAv",
            ["Senders:Email:Provider"] = "Smtp",
            ["Senders:Email:Smtp:Host"] = "h",
            ["Senders:Email:Smtp:FromAddress"] = "a@b.test",
            ["Senders:Sms:Provider"] = "Msegat",
            ["Senders:Sms:Msegat:UserName"] = "u",
            ["Senders:Sms:Msegat:ApiKey"] = "k",
            ["Senders:Sms:Msegat:Sender"] = sender,
            ["Sms:OtpCodeLength"] = length,
            ["Senders:Push:Provider"] = "Fcm",
            ["Senders:Push:Fcm:CredentialsJson"] = "{}",
        };
        if (text is not null)
        {
            v["Sms:Templates:Otp:AR"] = text;
            v["Sms:Templates:Otp:EN"] = text;
        }

        if (over is not null)
        {
            v["Sms:AllowFreeTestSenderInProduction"] = over.Value ? "true" : "false";
        }

        return v;
    }

    private static IConfiguration Cfg(Dictionary<string, string?> v) => new ConfigurationBuilder().AddInMemoryCollection(v).Build();

    private static IReadOnlyList<string> Check(Dictionary<string, string?> v) => ProductionStartupGuard.Check(Cfg(v), true, StartupHost.Api);

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void Off_refuses_the_test_sender_four_digits_and_the_test_text_as_before(bool? over)
    {
        var problems = Check(Api(over));
        Assert.Contains(problems, p => p.StartsWith("Senders:Sms:Msegat:Sender is the free test sender", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("Sms:OtpCodeLength", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("Sms:Templates:Otp:AR", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("Sms:Templates:Otp:EN", StringComparison.Ordinal));
    }

    [Fact]
    public void On_accepts_the_test_sender_four_digits_and_the_test_text() => Assert.Empty(Check(Api(true)));

    [Fact]
    public void On_still_refuses_codes_shorter_than_four_or_longer_than_eight()
    {
        Assert.Contains(Check(Api(true, length: "3")), p => p.StartsWith("Sms:OtpCodeLength", StringComparison.Ordinal));
        Assert.Contains(Check(Api(true, length: "9")), p => p.StartsWith("Sms:OtpCodeLength", StringComparison.Ordinal));
    }

    [Fact]
    public void On_does_not_relax_other_rules()
    {
        var v = Api(true);
        v["Senders:Sms:Provider"] = "Dev";
        v["Scanner:Provider"] = "DevStub";
        v["Senders:Email:Provider"] = "Dev";
        v["TestSupport:Enabled"] = "true";
        var problems = Check(v);
        Assert.Contains(problems, p => p.StartsWith("Senders:Sms:Provider must name a real", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("Scanner:Provider", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("Senders:Email:Provider must name a real", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("TestSupport:Enabled", StringComparison.Ordinal));
        var v2 = Api(true);
        v2.Remove("Senders:Sms:Msegat:ApiKey");
        Assert.Contains(Check(v2), p => p.Contains("Senders:Sms:Msegat:ApiKey is required", StringComparison.Ordinal));
        Assert.Contains(Check(Api(true, sender: "")), p => p.Contains("Senders:Sms:Msegat:Sender is required", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData(" TRUE ", true)]
    [InlineData("false", false)]
    [InlineData("yes", false)]
    [InlineData("1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void The_setting_is_parsed_strictly(string? value, bool expected)
        => Assert.Equal(expected, ProductionStartupGuard.TestSenderOverride(Cfg(new Dictionary<string, string?> { ["Sms:AllowFreeTestSenderInProduction"] = value })));

    [Fact]
    public void The_override_is_ignored_outside_Production()
        => Assert.Empty(ProductionStartupGuard.Check(Cfg(Api(true)), false, StartupHost.Api));

    private static SmsSettingsSnapshot Sms(string sender = "auth-mseg", int length = 4, string text = "Pin Code is: {code}")
        => new("Msegat", sender, text, text, length);

    [Fact]
    public void Effective_values_are_refused_off_and_accepted_on()
    {
        var off = Cfg(new() { ["Senders:Sms:Provider"] = "Msegat" });
        var on = Cfg(new() { ["Senders:Sms:Provider"] = "Msegat", ["Sms:AllowFreeTestSenderInProduction"] = "true" });
        Assert.Equal(3, ProductionStartupGuard.CheckEffectiveSms(Sms(), off).Count);
        Assert.Empty(ProductionStartupGuard.CheckEffectiveSms(Sms(), on));
        Assert.NotEmpty(ProductionStartupGuard.CheckEffectiveSms(Sms(length: 3), on));
        Assert.NotEmpty(ProductionStartupGuard.CheckEffectiveSms(Sms(sender: ""), on));
    }

    [Fact]
    public void The_settings_validator_allows_the_test_values_only_when_the_override_is_on()
    {
        var free = new SmsSettingsUpdate("Msegat", "auth-mseg", "Pin Code is: {code}", "Pin Code is: {code}", 4, 3, 3, 1440, "support@masar-tech.io", 1);
        var off = SmsSettingsAdminService.Validate(free, production: true);
        Assert.Equal(4, off.Count);   // senderName, both texts, code length
        Assert.Empty(SmsSettingsAdminService.Validate(free, production: true, testSenderOverride: true));
        Assert.Contains("senderName", SmsSettingsAdminService.Validate(free with { SenderName = "" }, production: true, testSenderOverride: true).Keys);
        Assert.Contains("provider", SmsSettingsAdminService.Validate(free with { Provider = "Dev" }, production: true, testSenderOverride: true).Keys);
        Assert.Contains("otpCodeLength", SmsSettingsAdminService.Validate(free with { OtpCodeLength = 3 }, production: true, testSenderOverride: true).Keys);
    }
}
