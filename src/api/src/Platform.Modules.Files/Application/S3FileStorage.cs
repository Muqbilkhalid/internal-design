using System.Net;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;

namespace Platform.Modules.Files.Application;

/// <summary>
/// Settings section <c>Storage:S3</c>. <see cref="AccessKey"/> and <see cref="SecretKey"/> are secrets (user-secrets, environment
/// or a secret store): when both are empty the SDK's default credential chain is used (instance role and so on).
/// </summary>
public sealed class S3StorageOptions
{
    /// <summary>Empty = AWS. Set it for MinIO or another S3-compatible provider.</summary>
    public string? ServiceUrl { get; set; }

    public string Region { get; set; } = "us-east-1";

    public string? Bucket { get; set; }

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    /// <summary>Null = true when <see cref="ServiceUrl"/> is set, false for AWS.</summary>
    public bool? ForcePathStyle { get; set; }

    /// <summary>Optional folder-like prefix for every key (for example <c>prod</c>).</summary>
    public string? KeyPrefix { get; set; }

    /// <summary><c>AES256</c> (default, SSE-S3) or <c>None</c>.</summary>
    public string ServerSideEncryption { get; set; } = "AES256";

    /// <summary>Names (never values) of the settings that are missing or wrong.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        const string s = "Storage:S3";
        if (string.IsNullOrWhiteSpace(Bucket)) problems.Add($"{s}:Bucket is required");
        if (string.IsNullOrWhiteSpace(AccessKey) != string.IsNullOrWhiteSpace(SecretKey)) problems.Add($"{s}:AccessKey and {s}:SecretKey must be set together (or both empty)");
        if (!string.IsNullOrWhiteSpace(ServiceUrl) && !Uri.TryCreate(ServiceUrl, UriKind.Absolute, out _)) problems.Add($"{s}:ServiceUrl must be an absolute URL");
        if (string.IsNullOrWhiteSpace(Region)) problems.Add($"{s}:Region is required");
        if (!ServerSideEncryption.Equals("AES256", StringComparison.OrdinalIgnoreCase) && !ServerSideEncryption.Equals("None", StringComparison.OrdinalIgnoreCase))
            problems.Add($"{s}:ServerSideEncryption must be AES256 or None");
        return problems;
    }

    /// <summary>Builds the AWS client from these settings.</summary>
    public IAmazonS3 CreateClient()
    {
        var config = new AmazonS3Config
        {
            // Third-party S3 providers do not all accept the SDK 4 default checksums: only send them where required.
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        };
        if (!string.IsNullOrWhiteSpace(ServiceUrl))
        {
            config.ServiceURL = ServiceUrl;
            config.AuthenticationRegion = Region;
            config.ForcePathStyle = ForcePathStyle ?? true;
        }
        else
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(Region);
            config.ForcePathStyle = ForcePathStyle ?? false;
        }

        return string.IsNullOrWhiteSpace(AccessKey)
            ? new AmazonS3Client(config)
            : new AmazonS3Client(new BasicAWSCredentials(AccessKey, SecretKey), config);
    }
}

/// <summary>
/// File bytes in an S3-compatible bucket. Downloads still go through the API's own signed links (the API streams the object),
/// so the bucket stays private and needs no CORS. <see cref="SaveAsync"/> never overwrites (conditional put, <c>If-None-Match: *</c>).
/// </summary>
public sealed class S3FileStorage : IFileStorage
{
    private readonly IAmazonS3 _s3;
    private readonly string _bucket;
    private readonly string _prefix;
    private readonly bool _sse;
    private readonly ILogger? _logger;

    public S3FileStorage(IAmazonS3 client, S3StorageOptions options, ILogger? logger = null)
    {
        _logger = logger;
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Bucket);
        _s3 = client;
        _bucket = options.Bucket;
        var prefix = (options.KeyPrefix ?? string.Empty).Trim().Trim('/');
        _prefix = prefix.Length == 0 ? string.Empty : prefix + "/";
        _sse = options.ServerSideEncryption.Equals("AES256", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Maps a storage key to the object key (prefix added). Refuses empty keys, a leading slash, backslashes and "..".</summary>
    public string ObjectKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.StartsWith('/') || key.Contains('\\') || key.Split('/').Any(p => p is ".." or "." or ""))
        {
            throw new InvalidOperationException("The storage key is not allowed.");
        }

        return _prefix + key;
    }

    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var request = new PutObjectRequest { BucketName = _bucket, Key = ObjectKey(key), IfNoneMatch = "*" };
        if (_sse) request.ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256;

        string? temp = null;
        try
        {
            if (content.CanSeek)
            {
                request.InputStream = content;
            }
            else
            {
                // PutObject needs the length up front: spool the (size-limited) upload to a temp file.
                temp = Path.GetTempFileName();
                await using (var t = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    await content.CopyToAsync(t, cancellationToken);
                }

                request.FilePath = temp;
            }

            await _s3.PutObjectAsync(request, cancellationToken);
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode == "NoSuchBucket")
        {
            throw BucketMissing(ex);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed || ex.ErrorCode == "PreconditionFailed")
        {
            throw new IOException("The storage key already exists.", ex);   // same contract as the local disk (FileMode.CreateNew)
        }
        finally
        {
            if (temp is not null) File.Delete(temp);
        }
    }

    public async Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken)
    {
        var objectKey = ObjectKey(key);
        try
        {
            var response = await _s3.GetObjectAsync(new GetObjectRequest { BucketName = _bucket, Key = objectKey }, cancellationToken);
            return new ResponseOwningStream(response);
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode == "NoSuchBucket")
        {
            throw BucketMissing(ex);
        }
        catch (AmazonS3Exception ex) when (IsNotFound(ex))
        {
            throw new FileNotFoundException("The stored file does not exist.", key, ex);
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await _s3.DeleteObjectAsync(new DeleteObjectRequest { BucketName = _bucket, Key = ObjectKey(key) }, cancellationToken);   // S3 delete is idempotent
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode == "NoSuchBucket")
        {
            throw BucketMissing(ex);
        }
    }

    public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await _s3.GetObjectMetadataAsync(new GetObjectMetadataRequest { BucketName = _bucket, Key = ObjectKey(key) }, cancellationToken);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode == "NoSuchBucket")
        {
            throw BucketMissing(ex);
        }
        catch (AmazonS3Exception ex) when (IsNotFound(ex))
        {
            // A HEAD answer has no body: a 404 can mean a missing key or a missing bucket. Look once whether the bucket exists.
            await EnsureBucketAsync(cancellationToken);
            return false;
        }
    }

    private bool _bucketVerified;

    private async Task EnsureBucketAsync(CancellationToken ct)
    {
        if (_bucketVerified) return;
        try
        {
            await _s3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = _bucket, Prefix = _prefix, MaxKeys = 1 }, ct);
            _bucketVerified = true;
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode == "NoSuchBucket")
        {
            throw BucketMissing(ex);
        }
        catch (AmazonS3Exception)
        {
            // No list right (a least-privilege policy may omit it) or another error: keep the plain "not found" answer.
        }
    }

    private InvalidOperationException BucketMissing(Exception inner)
    {
        // Configuration error, not a missing file: the value of Storage:S3:Bucket is not printed.
        _logger?.LogError("The S3 bucket does not exist or is not reachable: check Storage:S3:Bucket (and Storage:S3:ServiceUrl, Storage:S3:Region)");
        return new InvalidOperationException("The S3 bucket does not exist: check the setting Storage:S3:Bucket.", inner);
    }

    private static bool IsNotFound(AmazonS3Exception ex)
        => ex.ErrorCode != "NoSuchBucket" && (ex.StatusCode == HttpStatusCode.NotFound || ex.ErrorCode is "NoSuchKey" or "NotFound");

    /// <summary>Read-only stream over the S3 response that disposes the response with it.</summary>
    private sealed class ResponseOwningStream(GetObjectResponse response) : Stream
    {
        private readonly Stream _inner = response.ResponseStream;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => response.ContentLength;
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => _inner.ReadAsync(buffer, cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) response.Dispose();
            base.Dispose(disposing);
        }
    }
}
