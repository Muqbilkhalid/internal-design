using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.Modules.Notifications.Senders;
using Platform.SharedKernel;

namespace Platform.UnitTests;

public sealed class MsegatSmsSenderTests
{
    private const string Key = "SECRET-KEY-123";
    private const string User = "secret-user";
    private const string Number = "+966501234567";
    private const string Text = "رمز التحقق: 4821";

    private sealed record Seen(string Url, string Body);

    private sealed class Stub(params Func<HttpResponseMessage>[] replies) : HttpMessageHandler
    {
        private int _i;
        public List<Seen> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(new Seen(request.RequestUri!.ToString(), await request.Content!.ReadAsStringAsync(ct)));
            var reply = replies[Math.Min(_i++, replies.Length - 1)];
            return reply();
        }
    }

    private sealed class Throwing(Exception ex) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Calls++; throw ex; }
    }

    /// <summary>Timers fire at once and the requested waits are recorded, so tests never sleep.</summary>
    private sealed class InstantClock : TimeProvider
    {
        public List<TimeSpan> Waits { get; } = [];
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Waits.Add(dueTime);
            return base.CreateTimer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }

    private sealed class FixedSettings(string sender) : ISmsSettings
    {
        public Task<SmsSettingsSnapshot> GetAsync(CancellationToken cancellationToken)
            => Task.FromResult(new SmsSettingsSnapshot("Msegat", sender, SmsTemplates.DefaultOtpAr, SmsTemplates.DefaultOtpEn, 6));
    }

    private sealed class CaptureLogger : ILogger<MsegatSmsSender>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add(formatter(state, exception) + " | " + string.Join(",", (state as IEnumerable<KeyValuePair<string, object?>>)?.Select(p => $"{p.Key}={p.Value}") ?? []));
    }

    private static HttpResponseMessage Reply(string body, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Code(string code) => Reply($"{{\"code\":\"{code}\",\"message\":\"x\"}}");

    private static MsegatOptions Opts(int attempts = 3, decimal low = 0)
        => new() { UserName = User, ApiKey = Key, Sender = "auth-mseg", MaxAttempts = attempts, LowBalanceWarning = low };

    private static (MsegatSmsSender Sender, InstantClock Clock, CaptureLogger Log) Make(HttpMessageHandler h, MsegatOptions? o = null)
    {
        var clock = new InstantClock();
        var log = new CaptureLogger();
        var options = o ?? Opts();
        return (new MsegatSmsSender(new HttpClient(h), Options.Create(options), new FixedSettings(options.Sender!), log, clock), clock, log);
    }

    private static SmsMessage Sms() => new(Number, "otp", "ar", Text);

    [Fact]
    public async Task Success_sends_exact_body_without_plus_and_with_arabic()
    {
        var stub = new Stub(() => Code("1"));
        var (s, _, _) = Make(stub);
        await s.SendAsync(Sms(), CancellationToken.None);

        var req = Assert.Single(stub.Requests);
        Assert.Equal("https://www.msegat.com/gw/sendsms.php", req.Url);
        using var doc = JsonDocument.Parse(req.Body);
        var r = doc.RootElement;
        Assert.Equal("966501234567", r.GetProperty("numbers").GetString());
        Assert.Equal("auth-mseg", r.GetProperty("userSender").GetString());
        Assert.Equal(Text, r.GetProperty("msg").GetString());
        Assert.Equal(User, r.GetProperty("userName").GetString());
        Assert.Equal(Key, r.GetProperty("apiKey").GetString());
        Assert.Equal("UTF8", r.GetProperty("msgEncoding").GetString());
    }

    [Fact]
    public async Task Code_M0000_and_numeric_code_count_as_success()
    {
        var stub = new Stub(() => Code("M0000"), () => Reply("{\"code\":1,\"message\":\"Success\"}"));
        var (s, _, _) = Make(stub);
        await s.SendAsync(Sms(), CancellationToken.None);
        await s.SendAsync(Sms(), CancellationToken.None);
        Assert.Equal(2, stub.Requests.Count);
    }

    [Theory]
    [InlineData("M0003")]
    [InlineData("M0010")]
    [InlineData("M0011")]
    [InlineData("M0042")]
    public async Task Transient_code_is_retried_then_succeeds(string code)
    {
        var stub = new Stub(() => Code(code), () => Code(code), () => Code("1"));
        var (s, clock, _) = Make(stub);
        await s.SendAsync(Sms(), CancellationToken.None);
        Assert.Equal(3, stub.Requests.Count);
        Assert.Equal(2, clock.Waits.Count);
        if (code == "M0042") Assert.All(clock.Waits, w => Assert.Equal(TimeSpan.FromSeconds(1), w));
        else Assert.Equal([TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1)], clock.Waits);
    }

    [Fact]
    public async Task Http_5xx_is_retried_then_succeeds()
    {
        var stub = new Stub(() => Reply("oops", HttpStatusCode.BadGateway), () => Code("1"));
        var (s, _, _) = Make(stub);
        await s.SendAsync(Sms(), CancellationToken.None);
        Assert.Equal(2, stub.Requests.Count);
    }

    [Fact]
    public async Task Timeout_and_network_errors_are_retried_then_fail_as_unavailable()
    {
        foreach (Exception ex in new Exception[] { new TaskCanceledException("timeout"), new HttpRequestException("down") })
        {
            var h = new Throwing(ex);
            var (s, _, _) = Make(h);
            var e = await Assert.ThrowsAsync<SmsSendException>(() => s.SendAsync(Sms(), CancellationToken.None));
            Assert.Equal(SmsFailureReason.Unavailable, e.Reason);
            Assert.Equal(3, h.Calls);
        }
    }

    [Fact]
    public async Task Retries_exhausted_throws_unavailable_after_max_attempts()
    {
        var stub = new Stub(() => Code("M0010"));
        var (s, _, _) = Make(stub, Opts(attempts: 2));
        var e = await Assert.ThrowsAsync<SmsSendException>(() => s.SendAsync(Sms(), CancellationToken.None));
        Assert.Equal(SmsFailureReason.Unavailable, e.Reason);
        Assert.Equal("M0010", e.ProviderCode);
        Assert.Equal(2, stub.Requests.Count);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_retried()
    {
        var h = new Throwing(new TaskCanceledException("cancel"));
        var (s, _, _) = Make(h);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => s.SendAsync(Sms(), cts.Token));
        Assert.Equal(1, h.Calls);
    }

    [Theory]
    [InlineData("1060", SmsFailureReason.InsufficientBalance)]
    [InlineData("1064", SmsFailureReason.TextNotAllowed)]
    [InlineData("1110", SmsFailureReason.InvalidSender)]
    [InlineData("1120", SmsFailureReason.InvalidNumber)]
    [InlineData("1140", SmsFailureReason.MessageTooLong)]
    [InlineData("M0001", SmsFailureReason.MissingParameter)]
    [InlineData("M0002", SmsFailureReason.InvalidLogin)]
    [InlineData("M0034", SmsFailureReason.Rejected)]
    [InlineData("M0037", SmsFailureReason.IpNotAllowed)]
    [InlineData("M0040", SmsFailureReason.Rejected)]
    [InlineData("9999", SmsFailureReason.Unknown)]
    public async Task Permanent_code_is_mapped_and_not_retried(string code, SmsFailureReason reason)
    {
        var stub = new Stub(() => Code(code));
        var (s, clock, _) = Make(stub);
        var e = await Assert.ThrowsAsync<SmsSendException>(() => s.SendAsync(Sms(), CancellationToken.None));
        Assert.Equal(reason, e.Reason);
        Assert.Equal(code, e.ProviderCode);
        Assert.Single(stub.Requests);
        Assert.Empty(clock.Waits);
        Assert.DoesNotContain(Key, e.Message);
        Assert.DoesNotContain(Number, e.Message);
    }

    [Fact]
    public async Task Duplicate_1061_counts_as_sent()
    {
        var stub = new Stub(() => Code("1061"));
        var (s, _, _) = Make(stub);
        await s.SendAsync(Sms(), CancellationToken.None);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task Balance_is_parsed_and_low_balance_warns()
    {
        var stub = new Stub(() => Reply("272.6"));
        var (s, _, log) = Make(stub, Opts(low: 500));
        Assert.Equal(272.6m, await s.GetBalanceAsync(CancellationToken.None));
        Assert.Equal("https://www.msegat.com/gw/Credits.php", stub.Requests[0].Url);
        Assert.Contains(log.Lines, l => l.Contains("balance is low"));

        var (s2, _, log2) = Make(new Stub(() => Reply("272.6")), Opts(low: 100));
        await s2.GetBalanceAsync(CancellationToken.None);
        Assert.DoesNotContain(log2.Lines, l => l.Contains("balance is low"));
    }

    [Fact]
    public async Task Balance_error_code_throws_typed_exception()
    {
        var (s, _, _) = Make(new Stub(() => Reply("M0002")));
        var e = await Assert.ThrowsAsync<SmsSendException>(() => s.GetBalanceAsync(CancellationToken.None));
        Assert.Equal(SmsFailureReason.InvalidLogin, e.Reason);
    }

    [Fact]
    public async Task Logs_hold_no_secret_text_code_or_full_number()
    {
        var stub = new Stub(() => Code("M0010"), () => Code("1"));
        var (s, _, log) = Make(stub);
        await s.SendAsync(Sms(), CancellationToken.None);
        var all = string.Join("\n", log.Lines);
        Assert.NotEmpty(log.Lines);
        Assert.Contains("***567", all);
        Assert.Contains("otp", all);
        Assert.Contains("M0010", all);
        foreach (var forbidden in new[] { Key, User, "966501234567", "501234567", "4821", "رمز", "auth-mseg" })
            Assert.DoesNotContain(forbidden, all);
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Key")]
    [InlineData("Sender")]
    public void Registration_refuses_missing_setting_and_names_it_without_values(string missing)
    {
        var data = new Dictionary<string, string?>
        {
            ["Senders:Sms:Provider"] = "Msegat",
            ["Senders:Sms:Msegat:UserName"] = missing == "User" ? null : User,
            ["Senders:Sms:Msegat:ApiKey"] = missing == "Key" ? null : Key,
            ["Senders:Sms:Msegat:Sender"] = missing == "Sender" ? null : "auth-mseg",
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection(data).Build();
        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddMsegatSmsSender(config));
        var name = missing switch { "User" => "UserName", "Key" => "ApiKey", _ => "Sender" };
        Assert.Contains($"Senders:Sms:Msegat:{name}", ex.Message);
        Assert.DoesNotContain(Key, ex.Message);
        Assert.DoesNotContain(User, ex.Message);
    }

    [Fact]
    public void Registration_with_full_settings_resolves_the_msegat_sender()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Senders:Sms:Provider"] = "Msegat",
            ["Senders:Sms:Msegat:UserName"] = User,
            ["Senders:Sms:Msegat:ApiKey"] = Key,
            ["Senders:Sms:Msegat:Sender"] = "auth-mseg",
        }).Build();
        var services = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(config).AddMsegatSmsSender(config);
        using var sp = services.BuildServiceProvider();
        Assert.IsType<MsegatSmsSender>(sp.GetRequiredService<ISmsSender>());
        Assert.NotNull(sp.GetRequiredService<ISmsBalanceProvider>());
    }

    private static IConfiguration Cfg(string? provider, string? appMode = null, string? appModeKey = "APP_MODE")
    {
        var d = new Dictionary<string, string?> { ["Senders:Sms:Provider"] = provider };
        if (appMode is not null) d[appModeKey!] = appMode;
        return new ConfigurationBuilder().AddInMemoryCollection(d).Build();
    }

    [Theory]
    [InlineData("Msegat", "Production")]
    [InlineData("msegat", "Development")]
    [InlineData("Dev", "Development")]
    [InlineData("", "Staging")]
    [InlineData(null, "Development")]
    public void Choice_allowed(string? provider, string env)
    {
        var expected = string.Equals(provider, "msegat", StringComparison.OrdinalIgnoreCase)
            ? SmsSenderExtensions.SmsProviderChoice.Msegat : SmsSenderExtensions.SmsProviderChoice.Dev;
        Assert.Equal(expected, SmsSenderExtensions.Choose(Cfg(provider), env));
    }

    [Theory]
    [InlineData("Dev", "Production")]
    [InlineData("", "Production")]
    [InlineData(null, "Production")]
    [InlineData("Twilio", "Development")]
    [InlineData("Fake", "Staging")]
    public void Choice_refused(string? provider, string env)
        => Assert.Throws<InvalidOperationException>(() => SmsSenderExtensions.Choose(Cfg(provider), env));

    [Fact]
    public void Dev_sender_is_allowed_in_prelaunch_by_env_name_or_app_mode()
    {
        Assert.Equal(SmsSenderExtensions.SmsProviderChoice.Dev, SmsSenderExtensions.Choose(Cfg(null), "prelaunch"));
        Assert.Equal(SmsSenderExtensions.SmsProviderChoice.Dev, SmsSenderExtensions.Choose(Cfg("Dev", "prelaunch"), "Production"));
        Assert.Equal(SmsSenderExtensions.SmsProviderChoice.Dev, SmsSenderExtensions.Choose(Cfg("", "PreLaunch", "AppMode"), "Production"));
        Assert.Throws<InvalidOperationException>(() => SmsSenderExtensions.Choose(Cfg("Dev", "production"), "Production"));
    }
}
