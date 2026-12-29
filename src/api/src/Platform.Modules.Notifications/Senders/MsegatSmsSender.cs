using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Senders;

/// <summary>
/// Settings of the Msegat SMS sender (section <c>Senders:Sms:Msegat</c>, provider chosen by <c>Senders:Sms:Provider</c> = Msegat).
/// <see cref="UserName"/> and <see cref="ApiKey"/> come from user-secrets or environment variables only.
/// </summary>
public sealed class MsegatOptions
{
    public const string ProviderSetting = "Senders:Sms:Provider";
    public const string SectionName = "Senders:Sms:Msegat";

    public string? UserName { get; set; }
    public string? ApiKey { get; set; }
    /// <summary>The registered sender name (Msegat "userSender").</summary>
    public string? Sender { get; set; }
    public string BaseUrl { get; set; } = "https://www.msegat.com/gw/";
    public int TimeoutSeconds { get; set; } = 15;
    /// <summary>Total tries per SMS (first try plus retries) for transient errors.</summary>
    public int MaxAttempts { get; set; } = 3;
    /// <summary>A warning is logged when the account balance is below this value. 0 turns the warning off.</summary>
    public decimal LowBalanceWarning { get; set; }

    /// <summary>Returns the names (never the values) of the settings that are missing or wrong.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(UserName)) problems.Add($"{SectionName}:UserName is required");
        if (string.IsNullOrWhiteSpace(ApiKey)) problems.Add($"{SectionName}:ApiKey is required");
        if (string.IsNullOrWhiteSpace(Sender)) problems.Add($"{SectionName}:Sender is required");
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) problems.Add($"{SectionName}:BaseUrl must be an absolute https URL");
        if (TimeoutSeconds < 1) problems.Add($"{SectionName}:TimeoutSeconds must be at least 1");
        if (MaxAttempts is < 1 or > 10) problems.Add($"{SectionName}:MaxAttempts must be 1-10");
        if (LowBalanceWarning < 0) problems.Add($"{SectionName}:LowBalanceWarning must not be negative");
        return problems;
    }
}

public enum SmsFailureReason
{
    Unknown = 0,
    InsufficientBalance,   // 1060
    TextNotAllowed,        // 1064 (free OTP sender accepts only its fixed text)
    InvalidSender,         // 1110
    InvalidNumber,         // 1120
    MessageTooLong,        // 1140
    MissingParameter,      // M0001
    InvalidLogin,          // M0002
    IpNotAllowed,          // M0037
    Rejected,              // M0034, M0040 and other refusals
    Unavailable,           // transient errors that did not clear within MaxAttempts
}

/// <summary>A failed SMS send. Never carries the key, user name, text or phone number.</summary>
public sealed class SmsSendException : Exception
{
    public SmsSendException(SmsFailureReason reason, string? providerCode, string message, Exception? inner = null) : base(message, inner)
    {
        Reason = reason;
        ProviderCode = providerCode;
    }

    public SmsFailureReason Reason { get; }

    /// <summary>The Msegat code (for example 1060), or null for network errors.</summary>
    public string? ProviderCode { get; }
}

public interface ISmsBalanceProvider
{
    /// <summary>The remaining Msegat credit. Throws <see cref="SmsSendException"/> when the provider answers with an error code.</summary>
    Task<decimal> GetBalanceAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Sends SMS through Msegat's HTTP API. Transient errors (M0003, M0010, M0011, M0042, HTTP 5xx, timeouts, network errors) are retried
/// with a growing wait; everything else is thrown as a <see cref="SmsSendException"/>. A timeout may mean the SMS was accepted: the retry can
/// send a second text, which Msegat usually answers with 1061 (duplicate), and that counts as sent.
/// </summary>
public sealed class MsegatSmsSender : ISmsSender, ISmsBalanceProvider
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private readonly HttpClient _http;
    private readonly MsegatOptions _o;
    private readonly ILogger<MsegatSmsSender> _logger;
    private readonly TimeProvider _clock;
    private readonly ISmsSettings _settings;

    public MsegatSmsSender(HttpClient http, IOptions<MsegatOptions> options, ISmsSettings settings, ILogger<MsegatSmsSender> logger, TimeProvider? clock = null)
    {
        _http = http;
        _settings = settings;
        _o = options.Value;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = await _settings.GetAsync(cancellationToken);   // read per send: the sender name can change without a restart (CR-2)
        var body = JsonSerializer.Serialize(new
        {
            userName = _o.UserName,
            apiKey = _o.ApiKey,
            numbers = ToMsegatNumber(message.ToE164),
            userSender = settings.SenderName,
            msg = message.Text,
            msgEncoding = "UTF8",
        }, Json);
        var masked = Mask(message.ToE164);

        SmsSendException? last = null;
        for (var attempt = 1; attempt <= _o.MaxAttempts; attempt++)
        {
            string? code;
            try
            {
                var (status, text) = await PostAsync("sendsms.php", body, cancellationToken);
                if ((int)status >= 500)
                {
                    code = $"HTTP{(int)status}";
                    last = new SmsSendException(SmsFailureReason.Unavailable, code, $"Msegat answered HTTP {(int)status}.");
                    LogFailure(message.Template, masked, code, attempt, willRetry: attempt < _o.MaxAttempts);
                    await WaitAsync(attempt, rateLimited: false, cancellationToken);
                    continue;
                }

                code = ParseCode(text);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                // Timeout or network error: the request may or may not have arrived.
                code = ex is TaskCanceledException ? "timeout" : "network";
                last = new SmsSendException(SmsFailureReason.Unavailable, code, "Msegat could not be reached (" + code + ").", ex);
                LogFailure(message.Template, masked, code, attempt, willRetry: attempt < _o.MaxAttempts);
                await WaitAsync(attempt, rateLimited: false, cancellationToken);
                continue;
            }

            if (code is "1" or "M0000" or "1061")
            {
                _logger.LogInformation("SMS {Template} to {To} accepted by Msegat (code {Code}, attempt {Attempt})", message.Template, masked, code, attempt);
                return;
            }

            if (code is "M0003" or "M0010" or "M0011" or "M0042")
            {
                last = new SmsSendException(SmsFailureReason.Unavailable, code, $"Msegat temporary error {code}.");
                LogFailure(message.Template, masked, code, attempt, willRetry: attempt < _o.MaxAttempts);
                await WaitAsync(attempt, rateLimited: code == "M0042", cancellationToken);
                continue;
            }

            var ex2 = Map(code);
            LogFailure(message.Template, masked, code, attempt, willRetry: false);
            throw ex2;
        }

        throw last ?? new SmsSendException(SmsFailureReason.Unavailable, null, "Msegat did not answer.");
    }

    public async Task<decimal> GetBalanceAsync(CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new { userName = _o.UserName, apiKey = _o.ApiKey }, Json);
        var (status, text) = await PostAsync("Credits.php", body, cancellationToken);
        var trimmed = (text ?? "").Trim().Trim('"');
        if (decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out var balance))
        {
            if (_o.LowBalanceWarning > 0 && balance < _o.LowBalanceWarning)
                _logger.LogWarning("Msegat balance is low: {Balance} (warning level {Level})", balance, _o.LowBalanceWarning);
            return balance;
        }

        if ((int)status >= 500) throw new SmsSendException(SmsFailureReason.Unavailable, $"HTTP{(int)status}", $"Msegat answered HTTP {(int)status}.");
        throw Map(ParseCode(text));
    }

    private async Task<(HttpStatusCode Status, string? Text)> PostAsync(string path, string json, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(_o.BaseUrl.EndsWith('/') ? _o.BaseUrl : _o.BaseUrl + "/"), path))
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        using var response = await _http.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        return (response.StatusCode, text);
    }

    private Task WaitAsync(int attempt, bool rateLimited, CancellationToken cancellationToken)
    {
        if (attempt >= _o.MaxAttempts) return Task.CompletedTask;
        var delay = rateLimited ? TimeSpan.FromSeconds(1) : TimeSpan.FromMilliseconds(500 * Math.Pow(2, attempt - 1));
        return Task.Delay(delay, _clock, cancellationToken);
    }

    private void LogFailure(string template, string masked, string? code, int attempt, bool willRetry)
        => _logger.LogWarning("SMS {Template} to {To} failed with Msegat code {Code} (attempt {Attempt} of {Max}, retry {Retry})", template, masked, code, attempt, _o.MaxAttempts, willRetry);

    /// <summary>The reply is {"code":"1","message":"Success"} (the code may be text or a number); a bare code is accepted too.</summary>
    internal static string? ParseCode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();
        try
        {
            using var doc = JsonDocument.Parse(t);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("code", out var c))
                return c.ValueKind == JsonValueKind.String ? c.GetString() : c.ToString();
            if (root.ValueKind is JsonValueKind.String or JsonValueKind.Number) return root.ToString();
        }
        catch (JsonException)
        {
            // Not JSON: Msegat sometimes answers with the bare code.
        }

        return t.Length <= 16 ? t : null;
    }

    internal static SmsSendException Map(string? code) => code switch
    {
        "1060" => new(SmsFailureReason.InsufficientBalance, code, "Msegat balance is not enough (1060)."),
        "1064" => new(SmsFailureReason.TextNotAllowed, code, "Msegat refused the text for the free OTP sender (1064)."),
        "1110" => new(SmsFailureReason.InvalidSender, code, "Msegat sender name is wrong or not active (1110)."),
        "1120" => new(SmsFailureReason.InvalidNumber, code, "Msegat refused the phone number (1120)."),
        "1140" => new(SmsFailureReason.MessageTooLong, code, "Msegat refused the text: too long (1140)."),
        "M0001" => new(SmsFailureReason.MissingParameter, code, "Msegat says a parameter is missing (M0001)."),
        "M0002" => new(SmsFailureReason.InvalidLogin, code, "Msegat refused the user name or API key (M0002)."),
        "M0037" => new(SmsFailureReason.IpNotAllowed, code, "Msegat refused this server's IP address (M0037)."),
        "M0034" or "M0040" => new(SmsFailureReason.Rejected, code, $"Msegat rejected the request ({code})."),
        _ => new(SmsFailureReason.Unknown, code, $"Msegat answered with an unknown result ({code ?? "empty"})."),
    };

    /// <summary>+9665XXXXXXXX or 009665XXXXXXXX gives 9665XXXXXXXX (digits only, no plus, no leading zeros).</summary>
    internal static string ToMsegatNumber(string e164)
    {
        var digits = new string(e164.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("00", StringComparison.Ordinal)) digits = digits[2..];
        return digits;
    }

    internal static string Mask(string number)
    {
        var digits = new string(number.Where(char.IsAsciiDigit).ToArray());
        return digits.Length <= 3 ? "***" : "***" + digits[^3..];
    }
}

public static class SmsSenderExtensions
{
    public enum SmsProviderChoice { Dev, Msegat }

    /// <summary>
    /// Chooses the SMS sender. Msegat when <c>Senders:Sms:Provider</c> = Msegat; the dev sender (empty or Dev) only in Development, Staging
    /// or prelaunch mode (<c>APP_MODE=prelaunch</c>, which the VPS also uses as the environment name); anything else throws.
    /// </summary>
    public static SmsProviderChoice Choose(IConfiguration configuration, string environmentName)
    {
        var provider = configuration[MsegatOptions.ProviderSetting]?.Trim() ?? "";
        if (string.Equals(provider, "Msegat", StringComparison.OrdinalIgnoreCase)) return SmsProviderChoice.Msegat;
        if (provider.Length == 0 || string.Equals(provider, "Dev", StringComparison.OrdinalIgnoreCase))
        {
            if (IsDevEnvironment(configuration, environmentName)) return SmsProviderChoice.Dev;
            throw new InvalidOperationException($"{MsegatOptions.ProviderSetting} is empty or Dev, which is only allowed in Development, Staging or prelaunch mode. Set {MsegatOptions.ProviderSetting}=Msegat and the {MsegatOptions.SectionName} settings.");
        }

        throw new InvalidOperationException($"{MsegatOptions.ProviderSetting} is not supported; use Msegat (or Dev in Development, Staging or prelaunch mode).");
    }

    private static bool IsDevEnvironment(IConfiguration configuration, string environmentName)
    {
        static bool Is(string? v, string name) => string.Equals(v?.Trim(), name, StringComparison.OrdinalIgnoreCase);
        return Is(environmentName, "Development") || Is(environmentName, "Staging") || Is(environmentName, "prelaunch")
            || Is(configuration["APP_MODE"], "prelaunch") || Is(configuration["AppMode"], "prelaunch");
    }

    /// <summary>Registers the Msegat sender (typed HttpClient). Throws at startup, naming the settings (never their values), when it is not configured properly.</summary>
    public static IServiceCollection AddMsegatSmsSender(this IServiceCollection services, IConfiguration configuration)
    {
        var o = new MsegatOptions();
        configuration.GetSection(MsegatOptions.SectionName).Bind(o);
        var problems = o.Validate().Concat(ConfigSmsSettings.Validate(configuration)).ToList();
        if (problems.Count > 0)
            throw new InvalidOperationException($"{MsegatOptions.ProviderSetting}=Msegat but the Msegat settings are invalid: {string.Join("; ", problems)}.");
        services.Configure<MsegatOptions>(configuration.GetSection(MsegatOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ISmsSettings, ConfigSmsSettings>();
        services.AddHttpClient<ISmsSender, MsegatSmsSender>((sp, client) =>
            client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<MsegatOptions>>().Value.TimeoutSeconds));
        services.AddTransient<ISmsBalanceProvider>(sp => (MsegatSmsSender)sp.GetRequiredService<ISmsSender>());
        return services;
    }
}
