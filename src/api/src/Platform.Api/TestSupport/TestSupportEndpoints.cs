using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Platform.Api.TestSupport;

/// <summary>
/// Staging/dev only: lets automated tests (Playwright, Flutter integration_test) read the latest OTP / email code from the
/// development outbox. Registered only when <see cref="IsActive"/>; answers 404 (never 401/403) for a missing or wrong key
/// and for recipients that are not test recipients, so the endpoint does not reveal itself. Never active in Production.
/// </summary>
public static class TestSupportEndpoints
{
    public const string Path = "/api/test-support/outbox/latest";
    public const string KeyHeader = "X-Test-Support-Key";

    /// <summary>True only in Development or Staging, with TestSupport:Enabled=true and a non-empty TestSupport:ApiKey.</summary>
    public static bool IsActive(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        return (environment.IsDevelopment() || environment.IsStaging())
            && bool.TryParse(configuration["TestSupport:Enabled"], out var enabled) && enabled
            && !string.IsNullOrWhiteSpace(configuration["TestSupport:ApiKey"]);
    }

    /// <summary>Recipients the endpoint may answer for: uat-*, qa-*, *@dsr.local, and phones listed in TestSupport:AllowedPhones.</summary>
    public static bool IsTestRecipient(string? to, IEnumerable<string> allowedPhones)
    {
        if (string.IsNullOrWhiteSpace(to))
        {
            return false;
        }

        var value = to.Trim();
        if (value.Contains('@', StringComparison.Ordinal))
        {
            return value.StartsWith("uat-", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("qa-", StringComparison.OrdinalIgnoreCase)
                || value.EndsWith("@dsr.local", StringComparison.OrdinalIgnoreCase);
        }

        return allowedPhones.Any(p => string.Equals(p?.Trim(), value, StringComparison.Ordinal));
    }

    public static bool KeyMatches(string? supplied, string expected)
    {
        if (string.IsNullOrEmpty(supplied))
        {
            return false;
        }

        // Hash both so the compare is constant-time whatever the lengths.
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(supplied)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }

    public static void Map(WebApplication app)
    {
        app.MapGet(Path, (HttpContext http, IConfiguration config, Microsoft.Extensions.Options.IOptions<Senders.SendersOptions> senders, string? to, string? kind) =>
        {
            var expected = config["TestSupport:ApiKey"] ?? "";
            if (!KeyMatches(http.Request.Headers[KeyHeader].ToString(), expected))
            {
                return Results.NotFound();
            }

            var allowedPhones = config.GetSection("TestSupport:AllowedPhones").GetChildren().Select(c => c.Value ?? "").ToList();
            var otp = string.Equals(kind, "otp", StringComparison.OrdinalIgnoreCase);
            if ((!otp && !string.Equals(kind, "email", StringComparison.OrdinalIgnoreCase)) || !IsTestRecipient(to, allowedPhones))
            {
                return Results.NotFound();
            }

            var latest = ReadLatest(senders.Value.ResolveOutbox(), otp ? "sms" : "email", to!.Trim(), otp ? "ToE164" : "To");
            return latest is null ? Results.NotFound() : Results.Ok(latest);
        })
        .AllowAnonymous()
        .ExcludeFromDescription();
    }

    /// <summary>The newest outbox file for the recipient: code, link, token (when present), template and the time it was written.</summary>
    public static object? ReadLatest(string outbox, string folderName, string recipient, string recipientProperty)
    {
        var folder = System.IO.Path.Combine(outbox, folderName);
        if (!Directory.Exists(folder))
        {
            return null;
        }

        // File names start with a UTC timestamp, so descending name order is newest first.
        foreach (var file in Directory.EnumerateFiles(folder, "*.json").OrderByDescending(f => System.IO.Path.GetFileName(f), StringComparer.Ordinal))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                if (!root.TryGetProperty(recipientProperty, out var to) || !string.Equals(to.GetString(), recipient, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string? Data(string name) => root.TryGetProperty("Data", out var d) && d.ValueKind == JsonValueKind.Object
                    && d.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                var code = Data("code");
                var link = Data("link");
                if (code is null && link is null && Data("token") is null)
                {
                    continue;   // not a code message (a notification email)
                }

                return new
                {
                    code,
                    link,
                    token = Data("token"),
                    template = root.TryGetProperty("Template", out var t) ? t.GetString() : null,
                    sentAt = new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero),
                };
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                // a half-written or unreadable file: try the next older one
            }
        }

        return null;
    }
}
