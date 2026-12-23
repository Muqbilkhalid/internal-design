using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.Modules.Files.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Files.Application;

/// <summary>
/// Decides whether a signed-in user may read a file that is attached to a project. The Projects module (owner client) and later
/// the Workflow / Assignments modules (assigned freelancer) register their own rule; the uploader and admins are handled by
/// <see cref="FileService"/> itself.
/// </summary>
public interface IFileAccessRule
{
    Task<bool> CanReadAsync(CurrentUser user, FileRecord file, CancellationToken cancellationToken);
}

public sealed record FileDto(Guid Id, string Name, string ContentType, long SizeBytes, string Purpose, string ScanStatus, DateTimeOffset CreatedAt);

public sealed record DownloadLinkDto(string Url, DateTimeOffset ExpiresAt);

/// <summary>An opened file for the download response.</summary>
public sealed record FileDownload(Stream Content, string Name, string ContentType, long SizeBytes);

/// <summary>
/// Upload, scan, access check and download of files (NFR-05). The bytes are stored under a generated name, scanned, and the
/// file becomes usable only on a Clean verdict. Downloads always pass an access check (or a valid short-lived signature
/// that this service issued after one).
/// </summary>
public sealed class FileService(
    AppDbContext db,
    IFileStorage storage,
    IMalwareScanner scanner,
    DownloadLinkSigner signer,
    IEnumerable<IFileAccessRule> accessRules,
    IOptions<UploadOptions> options,
    TimeProvider clock,
    ILogger<FileService> logger)
{
    private const string ApiPrefix = "/api/v1/files/";

    /// <summary>Validates, stores and scans an upload. 422 <c>file_type_not_allowed</c> / <c>file_too_large</c> / <c>file_infected</c>, 503 <c>scanner_unavailable</c>.</summary>
    public async Task<Result<FileDto>> UploadAsync(CurrentUser user, string? purpose, string fileName, string? contentType, long declaredSize, Stream content, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(content);
        var parsedPurpose = FilePurposes.Parse(purpose);
        if (parsedPurpose is null)
        {
            return Result.Failure<FileDto>(FileErrors.Invalid("purpose", "invalid"));
        }

        var problem = UploadRules.Validate(fileName, contentType, declaredSize, options.Value.MaxBytes);
        if (problem is not null)
        {
            return Result.Failure<FileDto>(problem);
        }

        var id = Guid.CreateVersion7();
        var now = clock.GetUtcNow();
        var key = $"{now:yyyy}/{now:MM}/{id:N}";
        long size;
        byte[] hash;
        try
        {
            // Save first (counting bytes, hashing, enforcing the limit while streaming: the declared size is not trusted).
            await using var counted = new LimitedHashingStream(content, Math.Min(options.Value.MaxBytes, UploadRules.HardMaxBytes));
            await storage.SaveAsync(key, counted, ct);
            size = counted.Length;
            hash = counted.Hash();
            if (counted.Exceeded)
            {
                await storage.DeleteAsync(key, ct);
                return Result.Failure<FileDto>(FileErrors.TooLarge(Math.Min(options.Value.MaxBytes, UploadRules.HardMaxBytes)));
            }
        }
        catch
        {
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        if (size == 0)
        {
            await storage.DeleteAsync(key, ct);
            return Result.Failure<FileDto>(FileErrors.Invalid("file", "empty"));
        }

        var head = new byte[16];
        int headLength;
        await using (var peek = await storage.OpenReadAsync(key, ct))
        {
            headLength = await peek.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
        }

        if (!UploadRules.SignatureMatches(fileName, head.AsSpan(0, headLength)))
        {
            await storage.DeleteAsync(key, ct);
            return Result.Failure<FileDto>(FileErrors.TypeNotAllowed(UploadRules.ExtensionOf(fileName)));
        }

        ScanResult scan;
        await using (var scanStream = await storage.OpenReadAsync(key, ct))
        {
            scan = await scanner.ScanAsync(scanStream, ct);
        }

        if (scan.Verdict == ScanVerdict.Unavailable)
        {
            logger.LogError("File scan unavailable (engine {Engine}); upload {FileId} refused", scan.Engine, id);
            await storage.DeleteAsync(key, CancellationToken.None);
            return Result.Failure<FileDto>(FileErrors.ScannerUnavailable);
        }

        var infected = scan.Verdict == ScanVerdict.Infected;
        var record = new FileRecord
        {
            Id = id,
            StorageKey = key,
            OriginalName = UploadRules.SafeName(fileName),
            ContentType = UploadRules.CanonicalContentType(fileName),
            SizeBytes = size,
            Sha256 = hash,
            Purpose = parsedPurpose,
            UploadedBy = user.Id,
            UploadCompletedAt = now,
            ScanStatus = infected ? ScanStatuses.Infected : ScanStatuses.Clean,
            ScannedAt = now,
            ScanEngine = scan.Engine,
            CreatedAt = now,
            StorageDeletedAt = infected ? now : null,
        };
        db.Set<FileRecord>().Add(record);
        await db.SaveChangesAsync(ct);

        if (infected)
        {
            await storage.DeleteAsync(key, CancellationToken.None);   // the record stays (hash) so the rejection can be traced
            logger.LogWarning("Upload {FileId} by {UserId} rejected as infected: {Signature}", id, user.Id, scan.Signature);
            return Result.Failure<FileDto>(FileErrors.Infected);
        }

        return Result.Success(ToDto(record));
    }

    /// <summary>Metadata of a file the caller may see (404 otherwise).</summary>
    public async Task<Result<FileDto>> GetAsync(CurrentUser user, Guid id, CancellationToken ct)
    {
        var file = await FindReadableAsync(user, id, ct);
        return file is null ? Result.Failure<FileDto>(FileErrors.NotFound) : Result.Success(ToDto(file));
    }

    /// <summary>A 5-minute signed link to the content (the access check happens now).</summary>
    public async Task<Result<DownloadLinkDto>> CreateLinkAsync(CurrentUser user, Guid id, CancellationToken ct)
    {
        var file = await FindReadableAsync(user, id, ct);
        if (file is null)
        {
            return Result.Failure<DownloadLinkDto>(FileErrors.NotFound);
        }

        if (!file.IsUsable)
        {
            return Result.Failure<DownloadLinkDto>(FileErrors.NotReady);
        }

        var (expires, signature) = signer.Sign(file.Id);
        return Result.Success(new DownloadLinkDto($"{ApiPrefix}{file.Id}/content?expires={expires}&sig={signature}", DateTimeOffset.FromUnixTimeSeconds(expires)));
    }

    /// <summary>Opens the content for a signed-in user who may read the file.</summary>
    public async Task<Result<FileDownload>> OpenAsync(CurrentUser user, Guid id, CancellationToken ct)
    {
        var file = await FindReadableAsync(user, id, ct);
        return file is null ? Result.Failure<FileDownload>(FileErrors.NotFound) : await OpenFileAsync(file, ct);
    }

    /// <summary>Opens the content for a valid, unexpired signature issued by <see cref="CreateLinkAsync"/>.</summary>
    public async Task<Result<FileDownload>> OpenSignedAsync(Guid id, long expires, string? signature, CancellationToken ct)
    {
        if (!signer.IsValid(id, expires, signature))
        {
            return Result.Failure<FileDownload>(FileErrors.NotFound);
        }

        var file = await db.Set<FileRecord>().AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct);
        return file is null ? Result.Failure<FileDownload>(FileErrors.NotFound) : await OpenFileAsync(file, ct);
    }

    /// <summary>
    /// For other modules: a file the user uploaded, clean, not yet attached, with one of the allowed purposes (tracked entity so
    /// the caller can attach it). Returns null when any condition fails.
    /// </summary>
    public Task<FileRecord?> FindAttachableAsync(Guid userId, Guid fileId, string purpose, CancellationToken ct)
        => db.Set<FileRecord>().FirstOrDefaultAsync(
            f => f.Id == fileId && f.UploadedBy == userId && f.Purpose == purpose && f.ScanStatus == ScanStatuses.Clean
                 && f.StorageDeletedAt == null && f.AttachedAt == null, ct);

    private async Task<Result<FileDownload>> OpenFileAsync(FileRecord file, CancellationToken ct)
    {
        if (!file.IsUsable)
        {
            return Result.Failure<FileDownload>(FileErrors.NotReady);
        }

        try
        {
            return Result.Success(new FileDownload(await storage.OpenReadAsync(file.StorageKey, ct), file.OriginalName, file.ContentType, file.SizeBytes));
        }
        catch (FileNotFoundException)
        {
            logger.LogError("File {FileId} is in the database but its bytes are missing", file.Id);
            return Result.Failure<FileDownload>(FileErrors.NotReady);
        }
    }

    private async Task<FileRecord?> FindReadableAsync(CurrentUser user, Guid id, CancellationToken ct)
    {
        var file = await db.Set<FileRecord>().AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct);
        if (file is null)
        {
            return null;
        }

        if (file.UploadedBy == user.Id || user.IsInRole(Roles.Admin))
        {
            return file;
        }

        foreach (var rule in accessRules)
        {
            if (await rule.CanReadAsync(user, file, ct))
            {
                return file;
            }
        }

        return null;
    }

    private static FileDto ToDto(FileRecord f) => new(f.Id, f.OriginalName, f.ContentType, f.SizeBytes, f.Purpose, f.ScanStatus, f.CreatedAt);

    /// <summary>Read-through stream that counts and hashes the bytes and stops (marks <see cref="Exceeded"/>) when the limit is passed.</summary>
    private sealed class LimitedHashingStream(Stream inner, long limit) : Stream
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private long _length;

        public bool Exceeded { get; private set; }

        public byte[] Hash() => _hash.GetHashAndReset();

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => _length;

        public override long Position { get => _length; set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                return 0;
            }

            _length += read;
            if (_length > limit)
            {
                Exceeded = true;
                return 0;
            }

            _hash.AppendData(buffer.Span[..read]);
            return read;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _hash.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
