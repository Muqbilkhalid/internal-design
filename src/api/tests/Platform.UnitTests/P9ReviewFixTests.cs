using System.Net;
using System.Text.Json;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Platform.Modules.Files.Application;
using Platform.Modules.Notifications.Application;
using Platform.Modules.Notifications.Senders;
using Platform.SharedKernel;

namespace Platform.UnitTests;

/// <summary>p9 M1 t9: review fixes R-1 (no duplicate push), R-2 (NoSuchBucket), R-3 (reason for missing files).</summary>
public class P9ReviewFixTests
{
    // ---- R-1 ----

    private sealed class ScriptedPush(Func<string, int, Exception?> script) : IPushSender
    {
        public Dictionary<string, int> Attempts { get; } = new();
        public List<string> Sent { get; } = [];
        public List<PushMessage> Messages { get; } = [];

        public Task SendAsync(PushMessage message, CancellationToken ct)
        {
            var n = Attempts[message.Token] = Attempts.GetValueOrDefault(message.Token) + 1;
            Messages.Add(message);
            if (script(message.Token, n) is { } ex) throw ex;
            Sent.Add(message.Token);
            return Task.CompletedTask;
        }
    }

    private static HttpRequestException Http(HttpStatusCode code) => new("fail", null, code);

    private static (Guid, PushMessage) Target(string token) => (Guid.NewGuid(), new PushMessage(token, "IOS", "N-11", new Dictionary<string, string>(), "abc123"));

    private static Task<PushDeliveryResult> Run(ScriptedPush push, List<TimeSpan> waits, params (Guid, PushMessage)[] targets)
        => PushDelivery.SendToDevicesAsync(push, targets, (w, _) => { waits.Add(w); return Task.CompletedTask; }, NullLogger.Instance, default);

    [Fact]
    public async Task One_device_ok_and_the_other_always_5xx_is_not_an_error_and_the_first_is_sent_once()
    {
        var push = new ScriptedPush((t, _) => t == "bad" ? Http(HttpStatusCode.ServiceUnavailable) : null);
        var waits = new List<TimeSpan>();
        var r = await Run(push, waits, Target("good"), Target("bad"));
        Assert.Equal(1, r.Delivered);
        Assert.Equal(1, r.TransientFailures);
        Assert.Equal(1, push.Attempts["good"]);   // never repeated
        Assert.Equal(3, push.Attempts["bad"]);    // first try + 2 retries
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)], waits);
    }

    [Fact]
    public async Task All_devices_transient_reports_no_delivery_with_the_failure_for_the_outbox_retry()
    {
        var push = new ScriptedPush((_, _) => Http(HttpStatusCode.InternalServerError));
        var r = await Run(push, [], Target("a"), Target("b"));
        Assert.Equal(0, r.Delivered);
        Assert.Equal(2, r.TransientFailures);
        Assert.NotNull(r.FirstFailure);
    }

    [Fact]
    public async Task Transient_once_then_ok_is_delivered()
    {
        var push = new ScriptedPush((_, n) => n == 1 ? Http(HttpStatusCode.TooManyRequests) : null);
        var waits = new List<TimeSpan>();
        var r = await Run(push, waits, Target("a"));
        Assert.Equal((1, 0), (r.Delivered, r.TransientFailures));
        Assert.Single(waits);
    }

    [Fact]
    public async Task Retry_after_is_honoured_and_capped_at_ten_seconds()
    {
        HttpRequestException Limited(double s) { var e = Http(HttpStatusCode.TooManyRequests); e.Data[PushDelivery.RetryAfterKey] = s; return e; }
        var waits = new List<TimeSpan>();
        await Run(new ScriptedPush((_, n) => n == 1 ? Limited(7) : null), waits, Target("a"));
        Assert.Equal([TimeSpan.FromSeconds(7)], waits);
        waits.Clear();
        await Run(new ScriptedPush((_, n) => n == 1 ? Limited(120) : null), waits, Target("a"));
        Assert.Equal([TimeSpan.FromSeconds(10)], waits);
    }

    [Fact]
    public async Task Dead_tokens_are_reported_not_retried_and_do_not_block_the_others()
    {
        var push = new ScriptedPush((t, _) => t == "dead" ? new PushTokenInvalidException("x") : null);
        var dead = Target("dead");
        var r = await Run(push, [], dead, Target("ok"));
        Assert.Equal(1, r.Delivered);
        Assert.Equal([dead.Item1], r.DeadDevices);
        Assert.Equal(1, push.Attempts["dead"]);
    }

    [Fact]
    public async Task A_client_error_is_not_retried()
    {
        var push = new ScriptedPush((_, _) => Http(HttpStatusCode.Forbidden));
        var waits = new List<TimeSpan>();
        var r = await Run(push, waits, Target("a"));
        Assert.Equal((0, 0, 1), (r.Delivered, r.TransientFailures, r.OtherFailures));
        Assert.Empty(waits);
        Assert.Equal(1, push.Attempts["a"]);
    }

    [Fact]
    public async Task The_collapse_id_reaches_every_message_of_the_retries()
    {
        var push = new ScriptedPush((_, n) => n == 1 ? Http(HttpStatusCode.BadGateway) : null);
        await Run(push, [], Target("a"));
        Assert.All(push.Messages, m => Assert.Equal("abc123", m.CollapseId));
    }

    [Fact]
    public void Fcm_json_carries_the_collapse_fields_for_banners()
    {
        var m = new PushMessage("tok", "IOS", "N-11", new Dictionary<string, string> { ["projectId"] = "p" }, "outbox-id-1");
        var msg = JsonDocument.Parse(FcmPushSender.BuildBody(m, false)).RootElement.GetProperty("message");
        Assert.Equal("outbox-id-1", msg.GetProperty("android").GetProperty("collapse_key").GetString());
        Assert.Equal("outbox-id-1", msg.GetProperty("android").GetProperty("notification").GetProperty("tag").GetString());
        Assert.Equal("outbox-id-1", msg.GetProperty("apns").GetProperty("headers").GetProperty("apns-collapse-id").GetString());
        Assert.Equal("alert", msg.GetProperty("apns").GetProperty("headers").GetProperty("apns-push-type").GetString());
        Assert.Equal("high", msg.GetProperty("android").GetProperty("priority").GetString());
    }

    [Fact]
    public void Fcm_data_only_messages_collapse_too_but_have_no_notification_tag_and_no_id_means_no_fields()
    {
        var dataOnly = JsonDocument.Parse(FcmPushSender.BuildBody(new PushMessage("t", "ANDROID", "N-05", new Dictionary<string, string>(), "id9"), false)).RootElement.GetProperty("message");
        Assert.Equal("id9", dataOnly.GetProperty("android").GetProperty("collapse_key").GetString());
        Assert.False(dataOnly.GetProperty("android").TryGetProperty("notification", out _));
        var none = JsonDocument.Parse(FcmPushSender.BuildBody(new PushMessage("t", "ANDROID", "N-11", new Dictionary<string, string>()), false)).RootElement.GetProperty("message");
        Assert.False(none.GetProperty("android").TryGetProperty("collapse_key", out _));
        Assert.False(none.GetProperty("android").GetProperty("notification").TryGetProperty("tag", out _));
        Assert.False(none.GetProperty("apns").GetProperty("headers").TryGetProperty("apns-collapse-id", out _));
    }

    [Fact]
    public async Task Fcm_429_carries_retry_after_for_the_dispatcher()
    {
        var calls = 0;
        var handler = new RetryAfterHandler(() => ++calls);
        using var sender = new FcmPushSender(Options.Create(new FcmOptions()), TestKey(), NullLogger<FcmPushSender>.Instance, handler);
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => sender.SendAsync(new PushMessage("tok", "IOS", "N-11", new Dictionary<string, string>()), default));
        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
        Assert.Equal(7d, ex.Data[PushDelivery.RetryAfterKey]);
    }

    private sealed class RetryAfterHandler(Func<int> count) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            count();
            if (request.RequestUri!.Host != "fcm.googleapis.com")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"t","expires_in":3600}""") });
            var r = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("{}") };
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
            return Task.FromResult(r);
        }
    }

    private static FcmCredentials TestKey()
    {
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        var json = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["project_id"] = "demo", ["client_email"] = "svc@demo.iam.example", ["private_key"] = rsa.ExportPkcs8PrivateKeyPem(), ["token_uri"] = "https://oauth.test/token",
        });
        return FcmCredentials.TryParse(json)!;
    }

    // ---- R-2 ----

    private static AmazonS3Exception S3Error(HttpStatusCode code, string errorCode) => new("x", Amazon.Runtime.ErrorType.Sender, errorCode, "req", code);

    private static S3FileStorage Storage(Func<string, object?[], object?> handler)
        => new(FakeS3.Create(handler).Client, new S3StorageOptions { Bucket = "SECRET-BUCKET-NAME", ServerSideEncryption = "None" });

    [Fact]
    public async Task No_such_bucket_is_a_configuration_error_for_every_operation_and_never_prints_the_bucket()
    {
        var s = Storage((_, _) => S3Error(HttpStatusCode.NotFound, "NoSuchBucket"));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => s.OpenReadAsync("k", default));
        Assert.Contains("Storage:S3:Bucket", ex.Message);
        Assert.DoesNotContain("SECRET-BUCKET-NAME", ex.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.DeleteAsync("k", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.ExistsAsync("k", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.SaveAsync("k", new MemoryStream([1]), default));
    }

    [Fact]
    public async Task A_head_404_is_checked_against_the_bucket_once()
    {
        // HEAD answers have no body: 404 "NotFound". With a missing bucket the follow-up list says NoSuchBucket.
        var missingBucket = Storage((m, _) => m == "GetObjectMetadataAsync" ? S3Error(HttpStatusCode.NotFound, "NotFound") : S3Error(HttpStatusCode.NotFound, "NoSuchBucket"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => missingBucket.ExistsAsync("k", default));

        var lists = 0;
        var okBucket = Storage((m, _) => { if (m == "ListObjectsV2Async") { lists++; return new ListObjectsV2Response(); } return S3Error(HttpStatusCode.NotFound, "NotFound"); });
        Assert.False(await okBucket.ExistsAsync("k1", default));
        Assert.False(await okBucket.ExistsAsync("k2", default));
        Assert.Equal(1, lists);   // verified once, then cached
    }

    [Fact]
    public async Task A_missing_key_is_still_file_not_found()
    {
        var s = Storage((_, _) => S3Error(HttpStatusCode.NotFound, "NoSuchKey"));
        await Assert.ThrowsAsync<FileNotFoundException>(() => s.OpenReadAsync("k", default));
    }

    // ---- R-3 ----

    [Fact]
    public async Task Missing_locally_keys_are_logged_with_the_row_reason()
    {
        var src = new EmptyStorage();
        var dst = new EmptyStorage();
        var log = new List<string>();
        var reason = StorageCopyItem.DescribeRow("INFECTED", storageDeleted: true, deleteRequested: false);
        var r = await new StorageCopier(src, dst).RunAsync([new StorageCopyItem("a/b", 3, null, reason), new StorageCopyItem("c", 1, null)], false, log.Add, default);
        Assert.Equal(2, r.MissingLocally);
        Assert.Contains(log, l => l == "MISSING locally: a/b (scan INFECTED, storage deleted)");
        Assert.Contains(log, l => l == "MISSING locally: c");
    }

    [Fact]
    public void Row_reason_text()
    {
        Assert.Equal("scan CLEAN", StorageCopyItem.DescribeRow("CLEAN", false, false));
        Assert.Equal("scan REJECTED, storage deleted, delete requested", StorageCopyItem.DescribeRow("REJECTED", true, true));
    }

    private sealed class EmptyStorage : IFileStorage
    {
        public Task SaveAsync(string key, Stream content, CancellationToken ct) => Task.CompletedTask;
        public Task<Stream> OpenReadAsync(string key, CancellationToken ct) => throw new FileNotFoundException(key);
        public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
        public Task<bool> ExistsAsync(string key, CancellationToken ct) => Task.FromResult(false);
    }
}
