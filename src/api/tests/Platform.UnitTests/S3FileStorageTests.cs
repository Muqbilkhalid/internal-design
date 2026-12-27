using System.Net;
using System.Reflection;
using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.FileProviders;
using Platform.Modules.Files;
using Platform.Modules.Files.Application;

namespace Platform.UnitTests;

/// <summary>Stand-in for IAmazonS3: answers by method name through a delegate (no mocking library in this project).</summary>
public class FakeS3 : DispatchProxy
{
    public Func<string, object?[], object?> Handler { get; set; } = (_, _) => null;
    public List<(string Method, object?[] Args)> Calls { get; } = [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var name = targetMethod!.Name;
        Calls.Add((name, args ?? []));
        if (name == "Dispose") return null;
        var result = Handler(name, args ?? []);
        var rt = targetMethod.ReturnType;
        if (rt.IsGenericType && rt.GetGenericTypeDefinition() == typeof(Task<>))
        {
            var inner = rt.GetGenericArguments()[0];
            if (result is Exception ex)
                return typeof(Task).GetMethod(nameof(Task.FromException), 1, [typeof(Exception)])!.MakeGenericMethod(inner).Invoke(null, [ex]);
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(inner).Invoke(null, [result]);
        }

        return result is Exception e ? throw e : result;
    }

    public static (IAmazonS3 Client, FakeS3 Fake) Create(Func<string, object?[], object?> handler)
    {
        var client = Create<IAmazonS3, FakeS3>();
        var fake = (FakeS3)(object)client;
        fake.Handler = handler;
        return (client, fake);
    }
}

public class S3FileStorageTests
{
    private static S3FileStorage Make(IAmazonS3 c, string? prefix = null, string sse = "AES256")
        => new(c, new S3StorageOptions { Bucket = "b", KeyPrefix = prefix, ServerSideEncryption = sse });

    [Theory]
    [InlineData(null, "a/b.pdf", "a/b.pdf")]
    [InlineData("prod", "a/b.pdf", "prod/a/b.pdf")]
    [InlineData("/prod/x/", "k", "prod/x/k")]
    public void Keys_get_the_prefix(string? prefix, string key, string expected)
        => Assert.Equal(expected, Make(FakeS3.Create((_, _) => null).Client, prefix).ObjectKey(key));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_keys_are_refused(string key)
        => Assert.ThrowsAny<ArgumentException>(() => Make(FakeS3.Create((_, _) => null).Client).ObjectKey(key));

    [Theory]
    [InlineData("/abs")]
    [InlineData("../x")]
    [InlineData("a/../b")]
    [InlineData("a//b")]
    [InlineData("a\\b")]
    public void Unsafe_keys_are_refused(string key)
        => Assert.Throws<InvalidOperationException>(() => Make(FakeS3.Create((_, _) => null).Client).ObjectKey(key));

    private static AmazonS3Exception S3Error(HttpStatusCode code, string errorCode) => new("x", Amazon.Runtime.ErrorType.Sender, errorCode, "req", code);

    [Fact]
    public async Task Missing_object_on_read_is_file_not_found()
    {
        var (c, _) = FakeS3.Create((m, _) => m == "GetObjectAsync" ? S3Error(HttpStatusCode.NotFound, "NoSuchKey") : null);
        await Assert.ThrowsAsync<FileNotFoundException>(() => Make(c).OpenReadAsync("a/b", CancellationToken.None));
    }

    [Fact]
    public async Task Exists_maps_404_to_false_and_found_to_true()
    {
        var (missing, _) = FakeS3.Create((_, _) => S3Error(HttpStatusCode.NotFound, "NotFound"));
        Assert.False(await Make(missing).ExistsAsync("k", CancellationToken.None));
        var (found, _) = FakeS3.Create((_, _) => new GetObjectMetadataResponse());
        Assert.True(await Make(found).ExistsAsync("k", CancellationToken.None));
    }

    [Fact]
    public async Task Other_errors_are_not_swallowed()
    {
        var (c, _) = FakeS3.Create((_, _) => S3Error(HttpStatusCode.Forbidden, "AccessDenied"));
        await Assert.ThrowsAsync<AmazonS3Exception>(() => Make(c).OpenReadAsync("k", CancellationToken.None));
        await Assert.ThrowsAsync<AmazonS3Exception>(() => Make(c).ExistsAsync("k", CancellationToken.None));
    }

    [Fact]
    public async Task Save_sends_a_conditional_encrypted_put_with_the_prefixed_key()
    {
        PutObjectRequest? seen = null;
        var (c, _) = FakeS3.Create((m, a) => { if (m == "PutObjectAsync") seen = (PutObjectRequest)a[0]!; return new PutObjectResponse(); });
        await Make(c, "pre").SaveAsync("x/y", new MemoryStream([1, 2, 3]), CancellationToken.None);
        Assert.NotNull(seen);
        Assert.Equal("b", seen.BucketName);
        Assert.Equal("pre/x/y", seen.Key);
        Assert.Equal("*", seen.IfNoneMatch);
        Assert.Equal(ServerSideEncryptionMethod.AES256, seen.ServerSideEncryptionMethod);
    }

    [Fact]
    public async Task Save_without_sse_and_for_a_forward_only_stream_uses_a_temp_file()
    {
        PutObjectRequest? seen = null;
        long length = -1;
        var (c, _) = FakeS3.Create((m, a) =>
        {
            if (m == "PutObjectAsync") { seen = (PutObjectRequest)a[0]!; length = new FileInfo(seen.FilePath).Length; }
            return new PutObjectResponse();
        });
        await Make(c, sse: "None").SaveAsync("k", new ForwardOnly([9, 9, 9, 9]), CancellationToken.None);
        Assert.NotNull(seen);
        Assert.Null(seen.ServerSideEncryptionMethod);
        Assert.Equal(4, length);
        Assert.False(File.Exists(seen.FilePath));   // temp file removed
    }

    [Fact]
    public async Task Save_over_an_existing_key_throws_io_exception()
    {
        var (c, _) = FakeS3.Create((_, _) => S3Error(HttpStatusCode.PreconditionFailed, "PreconditionFailed"));
        await Assert.ThrowsAsync<IOException>(() => Make(c).SaveAsync("k", new MemoryStream([1]), CancellationToken.None));
    }

    [Fact]
    public async Task Read_returns_a_stream_that_disposes_the_response()
    {
        var response = new GetObjectResponse { ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes("hello")), ContentLength = 5 };
        var (c, _) = FakeS3.Create((_, _) => response);
        await using var s = await Make(c).OpenReadAsync("k", CancellationToken.None);
        using var reader = new StreamReader(s);
        Assert.Equal("hello", await reader.ReadToEndAsync());
    }

    private sealed class ForwardOnly(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    // ---- startup (DI switch) ----

    private sealed class Env : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Staging";
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "dsr-s3-test-root");
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IFileStorage Resolve(Dictionary<string, string?> values)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection().AddSingleton<IHostEnvironment>(new Env()).AddFilesModule(cfg);
        return services.BuildServiceProvider().GetRequiredService<IFileStorage>();
    }

    [Fact]
    public void S3_without_bucket_refuses_startup_naming_the_setting_only()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Resolve(new() { ["Storage:Provider"] = "S3", ["Storage:S3:SecretKey"] = "SECRETVALUE" }));
        Assert.Contains("Storage:S3:Bucket", ex.Message);
        Assert.Contains("Storage:S3:AccessKey", ex.Message);   // half-set key pair
        Assert.DoesNotContain("SECRETVALUE", ex.Message);
    }

    [Fact]
    public void S3_with_a_bucket_resolves_without_calling_the_network()
    {
        var storage = Resolve(new() { ["Storage:Provider"] = "s3", ["Storage:S3:Bucket"] = "b", ["Storage:S3:ServiceUrl"] = "http://127.0.0.1:1", ["Storage:S3:AccessKey"] = "a", ["Storage:S3:SecretKey"] = "s" });
        Assert.IsType<S3FileStorage>(storage);
    }

    [Fact]
    public void Unknown_provider_is_refused_and_local_is_the_default()
    {
        Assert.Throws<InvalidOperationException>(() => Resolve(new() { ["Storage:Provider"] = "Ftp" }));
        var local = Resolve(new() { ["Storage:LocalRootPath"] = Path.Combine(Path.GetTempPath(), "dsr-local-" + Guid.NewGuid().ToString("N")) });
        Assert.IsType<LocalDiskFileStorage>(local);
    }
}

/// <summary>
/// Integration test against a real S3-compatible server (MinIO). Skipped unless DSR_S3_TEST_URL is set, with
/// DSR_S3_TEST_ACCESS, DSR_S3_TEST_SECRET and DSR_S3_TEST_BUCKET.
/// </summary>
public class S3FileStorageIntegrationTests
{
    [Fact]
    public async Task Round_trip_against_a_real_server()
    {
        var url = Environment.GetEnvironmentVariable("DSR_S3_TEST_URL");
        if (string.IsNullOrWhiteSpace(url)) return;   // skipped
        var options = new S3StorageOptions
        {
            ServiceUrl = url,
            AccessKey = Environment.GetEnvironmentVariable("DSR_S3_TEST_ACCESS"),
            SecretKey = Environment.GetEnvironmentVariable("DSR_S3_TEST_SECRET"),
            Bucket = Environment.GetEnvironmentVariable("DSR_S3_TEST_BUCKET"),
            KeyPrefix = "it-" + Guid.NewGuid().ToString("N")[..8],
            ServerSideEncryption = "None",   // MinIO without a KMS refuses SSE-S3 requests
        };
        using var client = options.CreateClient();
        try { await client.PutBucketAsync(options.Bucket); } catch (AmazonS3Exception ex) when (ex.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists") { }
        var storage = new S3FileStorage(client, options);
        var ct = CancellationToken.None;

        var key = "2026/12/ملف-تصميم-عربي.bin";   // Arabic file name in the key
        var bytes = new byte[300_000];
        new Random(7).NextBytes(bytes);

        Assert.False(await storage.ExistsAsync(key, ct));
        await storage.SaveAsync(key, new MemoryStream(bytes), ct);
        Assert.True(await storage.ExistsAsync(key, ct));

        await using (var read = await storage.OpenReadAsync(key, ct))
        {
            var copy = new MemoryStream();
            await read.CopyToAsync(copy, ct);
            Assert.Equal(bytes, copy.ToArray());
        }

        await Assert.ThrowsAsync<IOException>(() => storage.SaveAsync(key, new MemoryStream([1, 2, 3]), ct));   // no overwrite
        await using (var again = await storage.OpenReadAsync(key, ct))
        {
            var copy = new MemoryStream();
            await again.CopyToAsync(copy, ct);
            Assert.Equal(bytes, copy.ToArray());   // original untouched
        }

        await storage.SaveAsync("plain/forward-only", new ForwardOnlyStream(bytes), ct);   // non-seekable upload path
        await storage.DeleteAsync("plain/forward-only", ct);

        await storage.DeleteAsync(key, ct);
        Assert.False(await storage.ExistsAsync(key, ct));
        await Assert.ThrowsAsync<FileNotFoundException>(() => storage.OpenReadAsync(key, ct));
        await storage.DeleteAsync(key, ct);   // deleting twice is fine
    }

    private sealed class ForwardOnlyStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }
}
