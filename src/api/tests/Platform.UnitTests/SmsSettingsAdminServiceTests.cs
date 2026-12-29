using Platform.Modules.Notifications.Settings;
using Platform.SharedKernel;

namespace Platform.UnitTests;

public sealed class SmsSettingsAdminServiceTests
{
    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private static SmsSettingsUpdate Good() => new("Msegat", "Masar", "رمز {code}", "Code {code}", 6, 3, 3, 1440, "support@masar-tech.io", 1);

    [Fact]
    public void A_good_update_has_no_errors()
    {
        Assert.Empty(SmsSettingsAdminService.Validate(Good(), production: false));
        Assert.Empty(SmsSettingsAdminService.Validate(Good(), production: true));
    }

    [Fact]
    public void Development_allows_the_free_test_values()
    {
        var free = Good() with { Provider = "Dev", SenderName = "auth-mseg", OtpTemplateEn = "Pin Code is: {code}", OtpCodeLength = 4 };
        Assert.Empty(SmsSettingsAdminService.Validate(free, production: false));
        var errors = SmsSettingsAdminService.Validate(free, production: true);
        Assert.Equal(["not_allowed_in_production"], errors["provider"]);
        Assert.Equal(["not_allowed_in_production"], errors["senderName"]);
        Assert.Equal(["not_allowed_in_production"], errors["otpTemplateEn"]);
        Assert.Equal(["not_allowed_in_production"], errors["otpCodeLength"]);
    }

    [Fact]
    public void The_test_limiter_allows_five_per_hour_per_admin_and_frees_slots_with_time()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        var limiter = new SmsTestLimiter(clock);
        var admin = Guid.NewGuid();
        for (var i = 0; i < 5; i++)
        {
            Assert.True(limiter.TryAcquire(admin, 5));
        }

        Assert.False(limiter.TryAcquire(admin, 5));
        Assert.True(limiter.TryAcquire(Guid.NewGuid(), 5));
        clock.Advance(TimeSpan.FromMinutes(59));
        Assert.False(limiter.TryAcquire(admin, 5));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.True(limiter.TryAcquire(admin, 5));
    }

    [Theory]
    [InlineData("+966512345678", "+9665****5678")]
    [InlineData("+966500000099", "+9665****0099")]
    public void The_number_is_masked(string e164, string expected) => Assert.Equal(expected, SmsSettingsAdminService.Mask(e164));
}
