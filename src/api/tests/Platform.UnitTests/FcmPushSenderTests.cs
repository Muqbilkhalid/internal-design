using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Platform.Modules.Notifications.Senders;
using Platform.SharedKernel;

namespace Platform.UnitTests;

public class FcmPushSenderTests
{
    private const string TokenUri = "https://oauth.test/token";

    /// <summary>A throwaway service-account key (generated here, never the real one).</summary>
    private static string KeyJson(string? projectId = "demo-project")
    {
        using var rsa = RSA.Create(2048);
        return JsonSerializer.Serialize(new Dictionary<string, string?>
        {
            ["type"] = "service_account", ["project_id"] = projectId, ["client_email"] = "svc@demo-project.iam.example",
            ["private_key"] = rsa.ExportPkcs8PrivateKeyPem(), ["token_uri"] = TokenUri,
        });
    }

    private sealed class Stub(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(Uri Uri, string? Auth, string Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Calls.Add((request.RequestUri!, request.Headers.Authorization?.Parameter, body));
            return respond(request, body);
        }

        public int TokenCalls => Calls.Count(c => c.Uri.ToString() == TokenUri);
        public IEnumerable<(Uri Uri, string? Auth, string Body)> Sends => Calls.Where(c => c.Uri.Host == "fcm.googleapis.com");
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string json) => new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static int _n;
    private static HttpResponseMessage TokenOk(int expiresIn = 3600) => Json(HttpStatusCode.OK, $$"""{"access_token":"at-{{Interlocked.Increment(ref _n)}}","expires_in":{{expiresIn}},"token_type":"Bearer"}""");

    private static (FcmPushSender Sender, FakeTimeProvider Clock) Make(Stub stub, bool validateOnly = false)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero));
        var sender = new FcmPushSender(Options.Create(new FcmOptions { ValidateOnly = validateOnly }), FcmCredentials.TryParse(KeyJson())!,
            NullLogger<FcmPushSender>.Instance, stub, clock);
        return (sender, clock);
    }

    private static PushMessage Msg(string token = "device-token-abcdef") => new(token, "IOS", "N-05", new Dictionary<string, string> { ["projectId"] = "p1", ["serviceId"] = "s1" });

    private static Stub Ok() => new((req, _) => req.RequestUri!.ToString() == TokenUri ? TokenOk() : Json(HttpStatusCode.OK, """{"name":"projects/demo-project/messages/1"}"""));

    [Fact]
    public async Task Exchanges_a_signed_jwt_then_sends_a_data_only_message()
    {
        var stub = Ok();
        var (sender, _) = Make(stub);
        await sender.SendAsync(Msg(), CancellationToken.None);

        var tokenCall = stub.Calls[0];
        var form = tokenCall.Body;
        Assert.Contains("grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Ajwt-bearer", form);
        var jwt = Uri.UnescapeDataString(form.Split("assertion=")[1]).Split('.');
        Assert.Equal(3, jwt.Length);
        var claims = JsonDocument.Parse(Convert.FromBase64String(jwt[1].Replace('-', '+').Replace('_', '/').PadRight((jwt[1].Length + 3) / 4 * 4, '='))).RootElement;
        Assert.Equal("svc@demo-project.iam.example", claims.GetProperty("iss").GetString());
        Assert.Equal("https://www.googleapis.com/auth/firebase.messaging", claims.GetProperty("scope").GetString());
        Assert.Equal(TokenUri, claims.GetProperty("aud").GetString());

        var send = Assert.Single(stub.Sends);
        Assert.Equal("https://fcm.googleapis.com/v1/projects/demo-project/messages:send", send.Uri.ToString());
        Assert.StartsWith("at-", send.Auth);
        var msg = JsonDocument.Parse(send.Body).RootElement.GetProperty("message");
        Assert.Equal("device-token-abcdef", msg.GetProperty("token").GetString());
        Assert.False(msg.TryGetProperty("notification", out _));   // data-only
        var data = msg.GetProperty("data");
        Assert.Equal("N-05", data.GetProperty("eventCode").GetString());
        Assert.Equal("p1", data.GetProperty("projectId").GetString());
        Assert.Equal("s1", data.GetProperty("serviceId").GetString());
        Assert.Equal("high", msg.GetProperty("android").GetProperty("priority").GetString());
        var apns = msg.GetProperty("apns");
        Assert.Equal("background", apns.GetProperty("headers").GetProperty("apns-push-type").GetString());
        Assert.Equal(1, apns.GetProperty("payload").GetProperty("aps").GetProperty("content-available").GetInt32());
        Assert.False(JsonDocument.Parse(send.Body).RootElement.TryGetProperty("validate_only", out _));
    }

    [Fact]
    public async Task Banner_events_carry_localized_keys_and_keep_the_data_block()
    {
        var stub = Ok();
        var m = new PushMessage("device-token-abcdef", "IOS", "N-11", new Dictionary<string, string> { ["projectId"] = "p1", ["serviceId"] = "s1" });
        await Make(stub).Sender.SendAsync(m, CancellationToken.None);

        var msg = JsonDocument.Parse(Assert.Single(stub.Sends).Body).RootElement.GetProperty("message");
        var n = msg.GetProperty("android").GetProperty("notification");
        Assert.Equal("push_n11_title", n.GetProperty("title_loc_key").GetString());
        Assert.Equal("push_n11_body", n.GetProperty("body_loc_key").GetString());
        Assert.Equal("masar_default", n.GetProperty("channel_id").GetString());
        Assert.False(n.TryGetProperty("title", out _) || n.TryGetProperty("body", out _) || n.TryGetProperty("body_loc_args", out _));
        Assert.Equal("high", msg.GetProperty("android").GetProperty("priority").GetString());

        var apns = msg.GetProperty("apns");
        Assert.Equal("alert", apns.GetProperty("headers").GetProperty("apns-push-type").GetString());
        Assert.Equal("10", apns.GetProperty("headers").GetProperty("apns-priority").GetString());
        var aps = apns.GetProperty("payload").GetProperty("aps");
        Assert.Equal("push_n11_title", aps.GetProperty("alert").GetProperty("title-loc-key").GetString());
        Assert.Equal("push_n11_body", aps.GetProperty("alert").GetProperty("loc-key").GetString());
        Assert.False(aps.TryGetProperty("content-available", out _));

        var data = msg.GetProperty("data");
        Assert.Equal("N-11", data.GetProperty("eventCode").GetString());
        Assert.Equal("p1", data.GetProperty("projectId").GetString());
        Assert.Equal("s1", data.GetProperty("serviceId").GetString());
        Assert.False(msg.TryGetProperty("notification", out _));
    }

    [Fact]
    public void Banner_keys_cover_exactly_the_client_push_events()
    {
        Assert.Equal("push_n03", FcmPushSender.BannerKey("N-03"));
        Assert.Equal("push_n21", FcmPushSender.BannerKey("N-21"));
        Assert.Null(FcmPushSender.BannerKey("N-05"));   // freelancer only: data-only
        Assert.Equal(11, FcmPushSender.BannerEvents.Count);
    }

    [Fact]
    public async Task Validate_only_is_added_when_asked()
    {
        var stub = Ok();
        await Make(stub, validateOnly: true).Sender.SendAsync(Msg(), CancellationToken.None);
        Assert.True(JsonDocument.Parse(Assert.Single(stub.Sends).Body).RootElement.GetProperty("validate_only").GetBoolean());
    }

    [Fact]
    public async Task Access_token_is_cached_and_refreshed_five_minutes_before_expiry()
    {
        var stub = new Stub((req, _) => req.RequestUri!.ToString() == TokenUri ? TokenOk(3600) : Json(HttpStatusCode.OK, "{}"));
        var (sender, clock) = Make(stub);
        await sender.SendAsync(Msg(), CancellationToken.None);
        await sender.SendAsync(Msg(), CancellationToken.None);
        Assert.Equal(1, stub.TokenCalls);
        clock.Advance(TimeSpan.FromMinutes(54));
        await sender.SendAsync(Msg(), CancellationToken.None);
        Assert.Equal(1, stub.TokenCalls);
        clock.Advance(TimeSpan.FromMinutes(2));   // 56 min: inside the 5-minute margin
        await sender.SendAsync(Msg(), CancellationToken.None);
        Assert.Equal(2, stub.TokenCalls);
    }

    [Fact]
    public async Task Unauthorized_clears_the_token_and_retries_once()
    {
        var sends = 0;
        var stub = new Stub((req, _) => req.RequestUri!.ToString() == TokenUri ? TokenOk()
            : ++sends == 1 ? Json(HttpStatusCode.Unauthorized, """{"error":{"status":"UNAUTHENTICATED"}}""") : Json(HttpStatusCode.OK, "{}"));
        await Make(stub).Sender.SendAsync(Msg(), CancellationToken.None);
        Assert.Equal(2, stub.TokenCalls);
        Assert.Equal(2, stub.Sends.Count());
    }

    [Fact]
    public async Task Second_unauthorized_throws()
    {
        var stub = new Stub((req, _) => req.RequestUri!.ToString() == TokenUri ? TokenOk() : Json(HttpStatusCode.Unauthorized, "{}"));
        await Assert.ThrowsAsync<HttpRequestException>(() => Make(stub).Sender.SendAsync(Msg(), CancellationToken.None));
        Assert.Equal(2, stub.Sends.Count());
    }

    [Theory]
    [InlineData(404, """{"error":{"code":404,"status":"NOT_FOUND","details":[{"errorCode":"UNREGISTERED"}]}}""")]
    [InlineData(400, """{"error":{"code":400,"status":"INVALID_ARGUMENT","message":"The registration token is not a valid FCM registration token"}}""")]
    public async Task Dead_tokens_throw_the_typed_exception(int code, string body)
    {
        var stub = new Stub((req, _) => req.RequestUri!.ToString() == TokenUri ? TokenOk() : Json((HttpStatusCode)code, body));
        var ex = await Assert.ThrowsAsync<PushTokenInvalidException>(() => Make(stub).Sender.SendAsync(Msg("secret-full-token-123456"), CancellationToken.None));
        Assert.DoesNotContain("secret-full-token", ex.Message);
    }

    [Fact]
    public async Task Invalid_argument_about_the_payload_is_not_a_dead_token()
    {
        var stub = new Stub((req, _) => req.RequestUri!.ToString() == TokenUri ? TokenOk()
            : Json(HttpStatusCode.BadRequest, """{"error":{"status":"INVALID_ARGUMENT","message":"Invalid value at message.data"}}"""));
        await Assert.ThrowsAsync<HttpRequestException>(() => Make(stub).Sender.SendAsync(Msg(), CancellationToken.None));
    }

    [Theory]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    public async Task Throttling_and_server_errors_throw_for_retry(int code)
    {
        var stub = new Stub((req, _) => req.RequestUri!.ToString() == TokenUri ? TokenOk() : Json((HttpStatusCode)code, """{"error":{"status":"UNAVAILABLE"}}"""));
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => Make(stub).Sender.SendAsync(Msg(), CancellationToken.None));
        Assert.Equal((HttpStatusCode)code, ex.StatusCode);
    }

    [Fact]
    public async Task Failed_token_exchange_throws()
    {
        var stub = new Stub((_, _) => Json(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}"""));
        await Assert.ThrowsAsync<HttpRequestException>(() => Make(stub).Sender.SendAsync(Msg(), CancellationToken.None));
        Assert.Empty(stub.Sends);
    }

    private static IConfiguration Config(Dictionary<string, string?> v) => new ConfigurationBuilder().AddInMemoryCollection(v).Build();

    [Fact]
    public void Fcm_without_credentials_refuses_startup_naming_settings_only()
    {
        var cfg = Config(new() { ["Senders:Push:Provider"] = "Fcm" });
        Assert.True(PushSenderExtensions.UsesFcm(cfg));
        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddFcmPushSender(cfg));
        Assert.Contains("Senders:Push:Fcm:CredentialsJson", ex.Message);
        Assert.Contains("Senders:Push:Fcm:CredentialsPath", ex.Message);
    }

    [Fact]
    public void Fcm_with_garbage_json_refuses_startup_without_echoing_it()
    {
        var cfg = Config(new() { ["Senders:Push:Provider"] = "Fcm", ["Senders:Push:Fcm:CredentialsJson"] = "not-a-key-SECRETVALUE" });
        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddFcmPushSender(cfg));
        Assert.DoesNotContain("SECRETVALUE", ex.Message);
    }

    [Fact]
    public void Fcm_with_missing_file_refuses_startup()
    {
        var cfg = Config(new() { ["Senders:Push:Provider"] = "Fcm", ["Senders:Push:Fcm:CredentialsPath"] = Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid() + ".json") });
        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddFcmPushSender(cfg));
        Assert.Contains("CredentialsPath", ex.Message);
    }

    [Fact]
    public void Key_without_project_id_needs_the_setting()
    {
        var cfg = Config(new() { ["Senders:Push:Provider"] = "Fcm", ["Senders:Push:Fcm:CredentialsJson"] = KeyJson(projectId: null) });
        Assert.Contains("ProjectId", Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddFcmPushSender(cfg)).Message);
        cfg = Config(new() { ["Senders:Push:Provider"] = "Fcm", ["Senders:Push:Fcm:CredentialsJson"] = KeyJson(projectId: null), ["Senders:Push:Fcm:ProjectId"] = "x" });
        new ServiceCollection().AddFcmPushSender(cfg);
    }

    [Fact]
    public void Valid_json_registers_the_sender_and_json_wins_over_path()
    {
        var cfg = Config(new() { ["Senders:Push:Provider"] = "fcm", ["Senders:Push:Fcm:CredentialsJson"] = KeyJson(), ["Senders:Push:Fcm:CredentialsPath"] = "missing.json" });
        using var sp = new ServiceCollection().AddLogging().AddFcmPushSender(cfg).BuildServiceProvider();
        Assert.IsType<FcmPushSender>(sp.GetRequiredService<IPushSender>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Dev")]
    public void Other_providers_do_not_select_fcm(string? provider)
        => Assert.False(PushSenderExtensions.UsesFcm(Config(new() { ["Senders:Push:Provider"] = provider })));

    /// <summary>
    /// Opt-in live check (set DSR_FCM_LIVE=1): real key from %LOCALAPPDATA%\dsr\firebase\*-firebase-adminsdk-*.json, validate_only,
    /// fake token. Pass = OAuth works and FCM answers about the token (dead-token exception), not 401/403.
    /// </summary>
    [Fact]
    public async Task Live_fcm_accepts_our_credentials_validate_only()
    {
        if (Environment.GetEnvironmentVariable("DSR_FCM_LIVE") != "1") return;   // skipped unless opted in
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "dsr", "firebase");
        var file = Directory.GetFiles(dir, "*-firebase-adminsdk-*.json").FirstOrDefault();
        Assert.NotNull(file);
        var credentials = FcmCredentials.TryParse(File.ReadAllText(file));
        Assert.NotNull(credentials);
        using var sender = new FcmPushSender(Options.Create(new FcmOptions { ValidateOnly = true }), credentials, NullLogger<FcmPushSender>.Instance);
        try
        {
            await sender.SendAsync(Msg("dsr-live-check-fake-token"), CancellationToken.None);
        }
        catch (PushTokenInvalidException)
        {
            // expected: auth worked, FCM judged the fake token
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            // also acceptable: 400 INVALID_ARGUMENT for the token
        }
    }
}
