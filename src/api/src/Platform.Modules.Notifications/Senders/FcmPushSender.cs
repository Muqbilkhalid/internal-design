using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.Modules.Notifications.Application;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Senders;

/// <summary>
/// Settings of the FCM push sender (section <c>Senders:Push:Fcm</c>). The service-account key is a secret: keep the file
/// outside the repository (<see cref="CredentialsPath"/>) or put its JSON in a secret store (<see cref="CredentialsJson"/>, wins).
/// </summary>
public sealed class FcmOptions
{
    public const string ProviderSetting = "Senders:Push:Provider";
    public const string SectionName = "Senders:Push:Fcm";

    public string? CredentialsPath { get; set; }
    public string? CredentialsJson { get; set; }
    /// <summary>Optional; defaults to <c>project_id</c> in the key.</summary>
    public string? ProjectId { get; set; }
    public int TimeoutSeconds { get; set; } = 15;
    /// <summary>FCM dry run (nothing is delivered). Used by the live check only.</summary>
    public bool ValidateOnly { get; set; }
}

/// <summary>The parts of a Google service-account key the sender needs. Never logged.</summary>
public sealed class FcmCredentials
{
    private FcmCredentials(string clientEmail, RSA key, Uri tokenUri, string? projectId)
    {
        ClientEmail = clientEmail;
        Key = key;
        TokenUri = tokenUri;
        ProjectId = projectId;
    }

    public string ClientEmail { get; }
    internal RSA Key { get; }
    public Uri TokenUri { get; }
    public string? ProjectId { get; }

    /// <summary>Parses the key JSON; returns null when it is not a usable service-account key.</summary>
    public static FcmCredentials? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            string? Get(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var email = Get("client_email");
            var pem = Get("private_key");
            var uri = Get("token_uri") ?? "https://oauth2.googleapis.com/token";
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(pem) || !Uri.TryCreate(uri, UriKind.Absolute, out var tokenUri)) return null;
            var rsa = RSA.Create();
            rsa.ImportFromPem(pem);
            return new FcmCredentials(email, rsa, tokenUri, Get("project_id"));
        }
        catch (Exception ex) when (ex is JsonException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>The device token is no longer valid (FCM 404 / UNREGISTERED or an invalid token): the caller should disable the device.</summary>
public sealed class PushTokenInvalidException(string message) : Exception(message);

/// <summary>
/// Sends data-only push messages through FCM HTTP v1. OAuth2 access tokens come from the service-account key (RS256 JWT,
/// exchanged at the key's token_uri) and are cached until 5 minutes before they expire. 404/UNREGISTERED throws
/// <see cref="PushTokenInvalidException"/>; other failures throw <see cref="HttpRequestException"/> so the dispatcher retries.
/// </summary>
public sealed class FcmPushSender : IPushSender, IDisposable
{
    private const string Scope = "https://www.googleapis.com/auth/firebase.messaging";
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    private readonly FcmOptions _options;
    private readonly FcmCredentials _credentials;
    private readonly ILogger<FcmPushSender> _logger;
    private readonly TimeProvider _clock;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpiresAt;

    public FcmPushSender(IOptions<FcmOptions> options, FcmCredentials credentials, ILogger<FcmPushSender> logger,
        HttpMessageHandler? handler = null, TimeProvider? clock = null)
    {
        _options = options.Value;
        _credentials = credentials;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds));
    }

    public async Task SendAsync(PushMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var projectId = !string.IsNullOrWhiteSpace(_options.ProjectId) ? _options.ProjectId : _credentials.ProjectId;
        var url = $"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(projectId!)}/messages:send";
        var body = BuildBody(message, _options.ValidateOnly);

        for (var attempt = 0; ; attempt++)
        {
            var token = await GetAccessTokenAsync(cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _http.SendAsync(request, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                _logger.LogInformation("Push {EventCode} sent to {Platform} device ...{TokenTail}", message.EventCode, message.Platform, Tail(message.Token));
                return;
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                await ClearTokenAsync(token, cancellationToken);   // the cached token was rejected: get a fresh one once
                continue;
            }

            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            var (status, detail) = ReadError(text);
            if (IsDeadToken(response.StatusCode, status, text))
            {
                _logger.LogWarning("FCM says the token ...{TokenTail} is not valid ({Status})", Tail(message.Token), status ?? ((int)response.StatusCode).ToString());
                throw new PushTokenInvalidException($"FCM rejected the device token ({status ?? ((int)response.StatusCode).ToString()})");
            }

            _logger.LogWarning("FCM send failed with HTTP {Code} {Status}", (int)response.StatusCode, status);
            var failure = new HttpRequestException($"FCM send failed: HTTP {(int)response.StatusCode} {status} {detail}".Trim(), null, response.StatusCode);
            if (response.Headers.RetryAfter?.Delta is { } wait) failure.Data[PushDelivery.RetryAfterKey] = wait.TotalSeconds;
            throw failure;
        }
    }

    /// <summary>Android notification channel the app creates for pushes (name and importance are in docs/build/p9-m1-notes.md).</summary>
    public const string AndroidChannelId = "masar_default";

    /// <summary>Client events that push a banner (NotificationRules: clients with the Push channel). Other events stay data-only.</summary>
    public static readonly IReadOnlySet<string> BannerEvents = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "N-03", "N-06", "N-09", "N-11", "N-14", "N-15", "N-16", "N-17", "N-18", "N-19", "N-21",
    };

    /// <summary>"N-03" becomes "push_n03"; null when the event has no banner.</summary>
    public static string? BannerKey(string eventCode)
        => BannerEvents.Contains(eventCode) ? "push_" + eventCode.Replace("-", "").ToLowerInvariant() : null;

    public static string BuildBody(PushMessage message, bool validateOnly)
    {
        var data = new Dictionary<string, string>(message.Data) { ["eventCode"] = message.EventCode };
        var key = BannerKey(message.EventCode);
        // A collapse id (the outbox message id) makes a repeated push replace the earlier banner instead of adding a second one.
        var collapse = string.IsNullOrWhiteSpace(message.CollapseId) ? null : message.CollapseId;
        var androidMap = new Dictionary<string, object> { ["priority"] = "high" };
        if (collapse is not null) androidMap["collapse_key"] = collapse;
        var apnsHeaders = new Dictionary<string, string> { ["apns-priority"] = "5", ["apns-push-type"] = "background" };
        if (collapse is not null) apnsHeaders["apns-collapse-id"] = collapse;
        object android = androidMap;
        object apns = new
        {
            // Apple requires priority 5 for background (content-available) pushes; 10 is rejected for that push type.
            headers = apnsHeaders,
            payload = new { aps = new Dictionary<string, int> { ["content-available"] = 1 } },
        };
        if (key is not null)
        {
            // Banner: the app's string resources hold the text per language (keys push_nXX_title / push_nXX_body); no text or personal data travels here.
            var notification = new Dictionary<string, string>
            {
                ["title_loc_key"] = $"{key}_title", ["body_loc_key"] = $"{key}_body", ["channel_id"] = AndroidChannelId,
            };
            if (collapse is not null) notification["tag"] = collapse;
            androidMap["notification"] = notification;
            apnsHeaders["apns-priority"] = "10";
            apnsHeaders["apns-push-type"] = "alert";
            apns = new
            {
                headers = apnsHeaders,
                payload = new
                {
                    aps = new Dictionary<string, object>
                    {
                        ["alert"] = new Dictionary<string, string> { ["title-loc-key"] = $"{key}_title", ["loc-key"] = $"{key}_body" },
                        ["sound"] = "default",
                    },
                },
            };
        }

        var payload = new Dictionary<string, object?>
        {
            ["message"] = new Dictionary<string, object?>
            {
                ["token"] = message.Token,
                ["data"] = data,   // kept for tap routing (eventCode, projectId, serviceId)
                ["android"] = android,
                ["apns"] = apns,
            },
        };
        if (validateOnly) payload["validate_only"] = true;
        return JsonSerializer.Serialize(payload);
    }

    private static bool IsDeadToken(HttpStatusCode code, string? status, string raw)
    {
        if (code == HttpStatusCode.NotFound || string.Equals(status, "UNREGISTERED", StringComparison.OrdinalIgnoreCase)) return true;
        return code == HttpStatusCode.BadRequest && string.Equals(status, "INVALID_ARGUMENT", StringComparison.OrdinalIgnoreCase)
            && (raw.Contains("message.token", StringComparison.OrdinalIgnoreCase) || raw.Contains("registration token", StringComparison.OrdinalIgnoreCase));
    }

    private static (string? Status, string? Message) ReadError(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.TryGetProperty("error", out var e))
            {
                var status = e.TryGetProperty("status", out var s) ? s.GetString() : null;
                var msg = e.TryGetProperty("message", out var m) ? m.GetString() : null;
                if (e.TryGetProperty("details", out var d) && d.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in d.EnumerateArray())
                    {
                        if (item.TryGetProperty("errorCode", out var c) && c.GetString() is { } ec) { status = ec; break; }
                    }
                }
                return (status, msg is null ? null : msg.Length > 200 ? msg[..200] : msg);
            }
        }
        catch (JsonException) { /* not JSON */ }
        return (null, null);
    }

    private static string Tail(string token) => token.Length <= 6 ? "***" : token[^6..];

    private async Task ClearTokenAsync(string rejected, CancellationToken ct)
    {
        await _tokenLock.WaitAsync(ct);
        try { if (_accessToken == rejected) _accessToken = null; }
        finally { _tokenLock.Release(); }
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        await _tokenLock.WaitAsync(ct);
        try
        {
            var now = _clock.GetUtcNow();
            if (_accessToken is not null && now < _accessTokenExpiresAt - RefreshMargin) return _accessToken;

            var assertion = BuildAssertion(now);
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion,
            });
            using var response = await _http.PostAsync(_credentials.TokenUri, form, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("FCM OAuth token exchange failed with HTTP {Code}", (int)response.StatusCode);
                throw new HttpRequestException($"FCM OAuth token exchange failed: HTTP {(int)response.StatusCode}", null, response.StatusCode);
            }

            using var doc = JsonDocument.Parse(text);
            var token = doc.RootElement.GetProperty("access_token").GetString() ?? throw new HttpRequestException("FCM OAuth answer has no access_token");
            var seconds = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var n) ? n : 3600;
            _accessToken = token;
            _accessTokenExpiresAt = now.AddSeconds(seconds);
            return token;
        }
        finally { _tokenLock.Release(); }
    }

    private string BuildAssertion(DateTimeOffset now)
    {
        static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("""{"alg":"RS256","typ":"JWT"}"""));
        var claims = B64(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["iss"] = _credentials.ClientEmail,
            ["scope"] = Scope,
            ["aud"] = _credentials.TokenUri.ToString(),
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddHours(1).ToUnixTimeSeconds(),
        }));
        var signing = $"{header}.{claims}";
        var sig = _credentials.Key.SignData(Encoding.ASCII.GetBytes(signing), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{signing}.{B64(sig)}";
    }

    public void Dispose()
    {
        _http.Dispose();
        _tokenLock.Dispose();
    }
}

public static class PushSenderExtensions
{
    /// <summary>True when <c>Senders:Push:Provider</c> is Fcm. Dev (or unset) keeps the host's development/logging sender.</summary>
    public static bool UsesFcm(IConfiguration configuration)
        => string.Equals(configuration[FcmOptions.ProviderSetting], "Fcm", StringComparison.OrdinalIgnoreCase);

    /// <summary>Registers the FCM sender. Throws at startup, naming the settings (never their values), when there is no usable key.</summary>
    public static IServiceCollection AddFcmPushSender(this IServiceCollection services, IConfiguration configuration)
    {
        var o = new FcmOptions();
        configuration.GetSection(FcmOptions.SectionName).Bind(o);
        var problems = new List<string>();
        string? json = o.CredentialsJson;
        if (string.IsNullOrWhiteSpace(json))
        {
            if (string.IsNullOrWhiteSpace(o.CredentialsPath)) problems.Add($"{FcmOptions.SectionName}:CredentialsJson or {FcmOptions.SectionName}:CredentialsPath is required");
            else if (!File.Exists(o.CredentialsPath)) problems.Add($"{FcmOptions.SectionName}:CredentialsPath does not point to an existing file");
            else json = File.ReadAllText(o.CredentialsPath);
        }

        FcmCredentials? credentials = null;
        if (problems.Count == 0)
        {
            credentials = FcmCredentials.TryParse(json);
            if (credentials is null) problems.Add($"{FcmOptions.SectionName}:CredentialsJson/CredentialsPath is not a valid Google service-account key");
            else if (string.IsNullOrWhiteSpace(o.ProjectId) && string.IsNullOrWhiteSpace(credentials.ProjectId)) problems.Add($"{FcmOptions.SectionName}:ProjectId is required (the key has none)");
        }

        if (o.TimeoutSeconds < 1) problems.Add($"{FcmOptions.SectionName}:TimeoutSeconds must be at least 1");
        if (problems.Count > 0)
            throw new InvalidOperationException($"{FcmOptions.ProviderSetting}=Fcm but the FCM settings are invalid: {string.Join("; ", problems)}.");

        services.Configure<FcmOptions>(configuration.GetSection(FcmOptions.SectionName));
        services.AddSingleton(credentials!);
        services.AddSingleton<IPushSender>(sp => new FcmPushSender(sp.GetRequiredService<IOptions<FcmOptions>>(), credentials!, sp.GetRequiredService<ILogger<FcmPushSender>>()));
        return services;
    }
}
