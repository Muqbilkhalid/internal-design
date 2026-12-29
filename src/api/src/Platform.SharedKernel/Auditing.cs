using System.Text.Json;
using System.Text.Json.Nodes;

namespace Platform.SharedKernel;

/// <summary>One audit row to write (SRS §9). <see cref="Before"/> / <see cref="After"/> are any serializable objects.</summary>
public sealed record AuditEntry(
    string Action,
    string EntityType,
    Guid EntityId,
    object? Before = null,
    object? After = null,
    string? Reason = null,
    Guid? ProjectId = null);

/// <summary>
/// Writes audit rows in the SAME unit of work as the change: <see cref="Record"/> only adds the row to the
/// <c>DbContext</c>; the caller's single <c>SaveChangesAsync</c> commits the change and its audit row together.
/// </summary>
public interface IAuditLog
{
    void Record(CurrentUser actor, AuditEntry entry);
}

/// <summary>The <c>audit_log.entity_type</c> values allowed by the database check constraint.</summary>
public static class AuditEntityTypes
{
    public const string User = "USER";
    public const string FreelancerProfile = "FREELANCER_PROFILE";
    public const string CatalogService = "CATALOG_SERVICE";
    public const string PropertyType = "PROPERTY_TYPE";
    public const string DesignStyle = "DESIGN_STYLE";
    public const string SpaceType = "SPACE_TYPE";
    public const string City = "CITY";
    public const string PlatformSettings = "PLATFORM_SETTINGS";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        "USER", "FREELANCER_PROFILE", "ROLE_GRANT", CatalogService, PropertyType, DesignStyle, SpaceType, City,
        "PROJECT", "PROJECT_SERVICE", "CHAT_MESSAGE", "RATING", "RETENTION_POLICY", PlatformSettings,
    };
}

/// <summary>Turns before/after objects into JSON and masks personal values (ERD §3.8: audit values are masked).</summary>
public static class AuditJson
{
    private static readonly HashSet<string> Personal = new(StringComparer.OrdinalIgnoreCase)
    {
        "email", "normalizedEmail", "mobile", "mobileE164", "phone", "fullName", "name", "password", "passwordHash",
        "token", "tokenHash", "securityStamp", "providerEmail", "providerKey", "bio", "comment",
    };

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>Camel-case JSON of <paramref name="value"/> with personal properties replaced by <c>***</c>; null stays null.</summary>
    public static string? Serialize(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var node = JsonSerializer.SerializeToNode(value, Options);
        Mask(node);
        return node?.ToJsonString(Options);
    }

    private static void Mask(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).ToList())
                {
                    if (Personal.Contains(key) && obj[key] is not null)
                    {
                        obj[key] = "***";
                    }
                    else
                    {
                        Mask(obj[key]);
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    Mask(item);
                }

                break;
        }
    }
}
