using Platform.SharedKernel;

namespace Platform.Modules.Files.Domain;

/// <summary>Table <c>files</c>: one uploaded file. The bytes live in <c>IFileStorage</c> under <see cref="StorageKey"/> (a generated name).</summary>
public sealed class FileRecord
{
    public Guid Id { get; set; }

    public string StorageKey { get; set; } = string.Empty;

    public string OriginalName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public byte[]? Sha256 { get; set; }

    public string Purpose { get; set; } = FilePurposes.ProjectReference;

    /// <summary>Set when the file is attached to a project (reference, design file, deliverable...).</summary>
    public Guid? ProjectId { get; set; }

    public Guid UploadedBy { get; set; }

    public DateTimeOffset? UploadCompletedAt { get; set; }

    public string ScanStatus { get; set; } = ScanStatuses.PendingScan;

    public DateTimeOffset? ScannedAt { get; set; }

    public string? ScanEngine { get; set; }

    public DateTimeOffset? AttachedAt { get; set; }

    public DateTimeOffset? StorageDeletedAt { get; set; }

    public DateTimeOffset? DeleteRequestedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Usable (can be attached or downloaded): scanned clean and the bytes still exist.</summary>
    public bool IsUsable => ScanStatus == ScanStatuses.Clean && StorageDeletedAt is null;
}

/// <summary>Values of <c>files.purpose</c> (check constraint ck_files__purpose).</summary>
public static class FilePurposes
{
    public const string ProjectReference = "PROJECT_REFERENCE";
    public const string ClientDesign = "CLIENT_DESIGN";
    public const string Deliverable = "DELIVERABLE";
    public const string ChatAttachment = "CHAT_ATTACHMENT";
    public const string InfoReply = "INFO_REPLY";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        ProjectReference, ClientDesign, Deliverable, ChatAttachment, InfoReply,
    };

    /// <summary>Parses the API value (<c>project_reference</c>, <c>PROJECT_REFERENCE</c>...) or returns null.</summary>
    public static string? Parse(string? value)
    {
        var normalized = value?.Trim().Replace('-', '_').ToUpperInvariant();
        return normalized is not null && All.Contains(normalized) ? normalized : null;
    }
}

/// <summary>Values of <c>files.scan_status</c>.</summary>
public static class ScanStatuses
{
    public const string PendingScan = "PENDING_SCAN";
    public const string Clean = "CLEAN";
    public const string Infected = "INFECTED";
}

/// <summary>Stable error codes of the file endpoints.</summary>
public static class FileErrors
{
    public static readonly Error NotFound = new("not_found", "The file does not exist or you cannot access it.");
    public static readonly Error ScannerUnavailable = new("scanner_unavailable", "The file could not be scanned right now. Try again later.");
    public static readonly Error Infected = new("file_infected", "The file was rejected by the malware scan.");
    public static readonly Error NotReady = new("file_not_ready", "The file is not available.");

    public static Error Invalid(string field, string rule) => new("validation_failed", "One or more fields are invalid.",
        new Dictionary<string, string[]> { [field] = [rule] });

    public static Error TypeNotAllowed(string extension) => new("file_type_not_allowed", "This file type is not allowed.",
        new Dictionary<string, string[]> { ["file"] = [string.IsNullOrEmpty(extension) ? "no_extension" : "type_" + extension] });

    public static Error TooLarge(long maxBytes) => new("file_too_large", $"The file is larger than {maxBytes / (1024 * 1024)} MB. Share large files as links.");
}

/// <summary>
/// The type and size allow-list (NFR-05): images (JPG, PNG, HEIC, WEBP), PDF, DWG, DXF, SKP, Office files, ZIP, MP4,
/// up to 100 MB. The extension and the declared content type must agree, and where the format has a fixed signature the
/// first bytes must match it (a renamed executable is refused).
/// </summary>
public static class UploadRules
{
    public const long HardMaxBytes = 100L * 1024 * 1024;
    private const string Octet = "application/octet-stream";

    private static readonly Dictionary<string, string[]> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jpg"] = ["image/jpeg"],
        ["jpeg"] = ["image/jpeg"],
        ["png"] = ["image/png"],
        ["webp"] = ["image/webp"],
        ["heic"] = ["image/heic", "image/heif"],
        ["pdf"] = ["application/pdf"],
        ["dwg"] = ["application/acad", "application/x-acad", "image/vnd.dwg", Octet],
        ["dxf"] = ["application/dxf", "image/vnd.dxf", "text/plain", Octet],
        ["skp"] = ["application/vnd.sketchup.skp", Octet],
        ["doc"] = ["application/msword", Octet],
        ["docx"] = ["application/vnd.openxmlformats-officedocument.wordprocessingml.document", Octet],
        ["xls"] = ["application/vnd.ms-excel", Octet],
        ["xlsx"] = ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", Octet],
        ["ppt"] = ["application/vnd.ms-powerpoint", Octet],
        ["pptx"] = ["application/vnd.openxmlformats-officedocument.presentationml.presentation", Octet],
        ["zip"] = ["application/zip", "application/x-zip-compressed", Octet],
        ["mp4"] = ["video/mp4"],
    };

    /// <summary>The allowed extensions (lower case, without the dot).</summary>
    public static IReadOnlyCollection<string> Extensions => Allowed.Keys;

    /// <summary>The lower-case extension without the dot, or an empty string.</summary>
    public static string ExtensionOf(string fileName)
    {
        var name = Path.GetFileName(fileName ?? string.Empty);
        var dot = name.LastIndexOf('.');
        return dot < 0 || dot == name.Length - 1 ? string.Empty : name[(dot + 1)..].ToLowerInvariant();
    }

    /// <summary>A display name without a path or control characters, at most 255 characters (the extension is kept).</summary>
    public static string SafeName(string fileName)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/'));
        name = new string(name.Where(c => !char.IsControl(c) && c is not ('<' or '>' or '"' or '|' or '?' or '*' or ':')).ToArray()).Trim();
        if (name.Length > 255)
        {
            var ext = ExtensionOf(name);
            name = name[..(255 - ext.Length - 1)] + "." + ext;
        }

        return name;
    }

    /// <summary>Checks name, declared type and size; returns the error or null.</summary>
    public static Error? Validate(string fileName, string? contentType, long size, long maxBytes)
    {
        if (string.IsNullOrWhiteSpace(SafeName(fileName)))
        {
            return FileErrors.Invalid("file", "name_required");
        }

        if (size <= 0)
        {
            return FileErrors.Invalid("file", "empty");
        }

        var limit = Math.Min(maxBytes, HardMaxBytes);
        if (size > limit)
        {
            return FileErrors.TooLarge(limit);
        }

        var ext = ExtensionOf(fileName);
        if (!Allowed.TryGetValue(ext, out var types))
        {
            return FileErrors.TypeNotAllowed(ext);
        }

        var declared = (contentType ?? string.Empty).Split(';')[0].Trim();
        if (declared.Length > 0 && !types.Contains(declared, StringComparer.OrdinalIgnoreCase))
        {
            return FileErrors.TypeNotAllowed(ext);
        }

        return null;
    }

    /// <summary>The content type stored and served for the extension (never the client's free text).</summary>
    public static string CanonicalContentType(string fileName)
        => Allowed.TryGetValue(ExtensionOf(fileName), out var types) ? (types[0] == Octet ? Octet : types[0]) : Octet;

    /// <summary>True when the first bytes match the format of the extension (formats without a fixed signature always match).</summary>
    public static bool SignatureMatches(string fileName, ReadOnlySpan<byte> head)
    {
        switch (ExtensionOf(fileName))
        {
            case "jpg" or "jpeg":
                return head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF;
            case "png":
                return head.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
            case "pdf":
                return head.IndexOf("%PDF-"u8) is >= 0 and < 1024;
            case "webp":
                return head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head.Slice(8, 4).SequenceEqual("WEBP"u8);
            case "zip" or "docx" or "xlsx" or "pptx":
                return head.StartsWith("PK"u8);
            case "mp4" or "heic":
                return head.Length >= 12 && head.Slice(4, 4).SequenceEqual("ftyp"u8);
            case "doc" or "xls" or "ppt":
                return head.StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 });
            case "dwg":
                return head.StartsWith("AC"u8);
            default:
                return true;
        }
    }
}
