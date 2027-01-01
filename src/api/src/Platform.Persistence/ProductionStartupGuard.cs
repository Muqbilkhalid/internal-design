using Microsoft.Extensions.Configuration;
using Platform.SharedKernel;

namespace Platform.Persistence;

/// <summary>Which process is starting (the rules differ a little).</summary>
public enum StartupHost
{
    Api,
    Worker,
}

/// <summary>
/// B5 M1: in Production the API and the Worker refuse to start (one clear error listing every problem) when a development
/// sender or the DevStub malware scanner is configured, or when a required key or connection string is missing.
/// Reports setting NAMES only, never values. Other environments are not checked.
/// </summary>
public static class ProductionStartupGuard
{
    /// <summary>Sender providers that are only for development and tests.</summary>
    private static readonly string[] NonProductionProviders = ["", "dev", "devstub", "fake", "logging", "none"];

    public const int MinimumSigningKeyLength = 32;

    /// <summary>
    /// CR-5 (p13): <c>Sms:AllowFreeTestSenderInProduction</c> lets Production run with the Msegat free-test sender (auth-mseg, 4-8 digit code,
    /// fixed text "Pin Code is: {code}"). A SERVER setting only (never editable through the API); parsed strictly: anything but "true" is false.
    /// </summary>
    public static bool TestSenderOverride(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return bool.TryParse(configuration["Sms:AllowFreeTestSenderInProduction"]?.Trim(), out var on) && on;
    }

    /// <summary>Every problem found for the given settings (empty = fine). Only Production is checked.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration, bool isProduction, StartupHost host)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var problems = new List<string>();
        if (!isProduction)
        {
            return problems;
        }

        var testOverride = TestSenderOverride(configuration);

        void Required(string key)
        {
            if (string.IsNullOrWhiteSpace(configuration[key]))
            {
                problems.Add($"{key} is required in Production (set {key.Replace(":", "__")}).");
            }
        }

        void Sender(string kind)
        {
            var provider = configuration[$"Senders:{kind}:Provider"]?.Trim().ToLowerInvariant() ?? "";
            if (NonProductionProviders.Contains(provider))
            {
                problems.Add($"Senders:{kind}:Provider must name a real {kind.ToLowerInvariant()} provider in Production; the development/logging sender is refused (set Senders__{kind}__Provider).");
                return;
            }

            // Email and push have one real implementation each; an unknown name would fail only at the first send.
            var known = kind switch { "Email" => "smtp", "Push" => "fcm", "Sms" => "msegat", _ => null };
            if (known is not null && provider != known)
            {
                problems.Add($"Senders:{kind}:Provider is not supported; use {char.ToUpperInvariant(known[0])}{known[1..]} (set Senders__{kind}__Provider).");
                return;
            }

            if (kind == "Email")
            {
                Required("Senders:Email:Smtp:Host");
                Required("Senders:Email:Smtp:FromAddress");
                if (string.Equals(configuration["Senders:Email:Smtp:Security"]?.Trim(), "None", StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add("Senders:Email:Smtp:Security must not be None in Production (use StartTls or SslOnConnect; set Senders__Email__Smtp__Security).");
                }

                if (!string.IsNullOrWhiteSpace(configuration["Senders:Email:Smtp:Username"]))
                {
                    Required("Senders:Email:Smtp:Password");
                }
            }
            else if (kind == "Push")
            {
                var json = configuration["Senders:Push:Fcm:CredentialsJson"];
                var path = configuration["Senders:Push:Fcm:CredentialsPath"];
                if (string.IsNullOrWhiteSpace(json) && string.IsNullOrWhiteSpace(path))
                {
                    problems.Add("Senders:Push:Fcm:CredentialsJson or Senders:Push:Fcm:CredentialsPath is required in Production (set Senders__Push__Fcm__CredentialsJson from the secret store).");
                }
                else if (string.IsNullOrWhiteSpace(json) && !File.Exists(path))
                {
                    problems.Add("Senders:Push:Fcm:CredentialsPath must point to an existing file (set Senders__Push__Fcm__CredentialsPath).");
                }

                if (bool.TryParse(configuration["Senders:Push:Fcm:ValidateOnly"], out var validateOnly) && validateOnly)
                {
                    problems.Add("Senders:Push:Fcm:ValidateOnly must not be true in Production (nothing would be delivered; unset Senders__Push__Fcm__ValidateOnly).");
                }
            }
            else if (kind == "Sms")
            {
                Required("Senders:Sms:Msegat:UserName");
                Required("Senders:Sms:Msegat:ApiKey");
                Required("Senders:Sms:Msegat:Sender");
                // p9 M2 t2: the free Msegat test sender and its fixed text are for staging only; real users need a registered sender and a >= 6 digit code.
                if (!testOverride && string.Equals(configuration["Senders:Sms:Msegat:Sender"]?.Trim(), "auth-mseg", StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add("Senders:Sms:Msegat:Sender is the free test sender (auth-mseg), which is refused in Production (set Senders__Sms__Msegat__Sender to the registered sender name).");
                }

                var length = configuration["Sms:OtpCodeLength"];
                if (!int.TryParse(length, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n))
                {
                    if (!string.IsNullOrWhiteSpace(length))
                    {
                        problems.Add($"Sms:OtpCodeLength must be a whole number from {(testOverride ? 4 : 6)} to 8 in Production (set Sms__OtpCodeLength).");
                    }   // empty = the built-in default, 6
                }
                else if (n < (testOverride ? 4 : 6) || n > 8)
                {
                    problems.Add($"Sms:OtpCodeLength must be from {(testOverride ? 4 : 6)} to 8 in Production (set Sms__OtpCodeLength).");
                }

                foreach (var language in new[] { "AR", "EN" })
                {
                    var key = $"Sms:Templates:Otp:{language}";
                    if (!testOverride && string.Equals(configuration[key]?.Trim(), "Pin Code is: {code}", StringComparison.OrdinalIgnoreCase))
                    {
                        problems.Add($"{key} is the free-test text (Pin Code is: {{code}}), which is refused in Production (set {key.Replace(":", "__")}).");
                    }
                }
            }
        }

        void Storage()
        {
            var provider = configuration["Storage:Provider"]?.Trim().ToLowerInvariant() ?? "";
            if (provider is "" or "local")
            {
                return;   // local disk: allowed while there is a single API instance
            }

            if (provider != "s3")
            {
                problems.Add("Storage:Provider is not supported; use Local or S3 (set Storage__Provider).");
                return;
            }

            Required("Storage:S3:Bucket");
            var hasAccess = !string.IsNullOrWhiteSpace(configuration["Storage:S3:AccessKey"]);
            var hasSecret = !string.IsNullOrWhiteSpace(configuration["Storage:S3:SecretKey"]);
            if (hasAccess != hasSecret)
            {
                problems.Add("Storage:S3:AccessKey and Storage:S3:SecretKey must be set together, or both left empty to use the instance role (set Storage__S3__AccessKey and Storage__S3__SecretKey).");
            }

            var url = configuration["Storage:S3:ServiceUrl"];
            if (!string.IsNullOrWhiteSpace(url) && !Uri.TryCreate(url, UriKind.Absolute, out _))
            {
                problems.Add("Storage:S3:ServiceUrl must be an absolute URL (set Storage__S3__ServiceUrl).");
            }
        }

        void PoolCap(string key)
        {
            // PERF-02: an uncapped pool (Npgsql default 100) per instance can exhaust the PostgreSQL connection slots.
            var value = configuration[key];
            if (!string.IsNullOrWhiteSpace(value) && !HasPoolCap(value))
            {
                problems.Add($"{key} must set 'Maximum Pool Size' in Production (PERF-02); put it inside {key.Replace(":", "__")}.");
            }
        }

        if (bool.TryParse(configuration["TestSupport:Enabled"], out var testSupport) && testSupport)
        {
            problems.Add("TestSupport:Enabled must not be true in Production (the test outbox endpoint is for staging and development only; unset TestSupport__Enabled).");
        }

        Required("ConnectionStrings:Default");
        PoolCap("ConnectionStrings:Default");
        if (host == StartupHost.Api)
        {
            // SEC-04: behind a load balancer the client IP comes from X-Forwarded-For; trust only the listed proxies.
            var forwardedOff = string.Equals(configuration["ForwardedHeaders:Enabled"], "false", StringComparison.OrdinalIgnoreCase);
            if (!forwardedOff && !configuration.GetSection("ForwardedHeaders:KnownProxies").GetChildren().Any(c => !string.IsNullOrWhiteSpace(c.Value))
                && !configuration.GetSection("ForwardedHeaders:KnownNetworks").GetChildren().Any(c => !string.IsNullOrWhiteSpace(c.Value)))
            {
                problems.Add("ForwardedHeaders:KnownProxies or ForwardedHeaders:KnownNetworks is required in Production (set ForwardedHeaders__KnownProxies__0), or ForwardedHeaders:Enabled=false when no proxy is in front.");
            }

            Required("Jwt:PrivateKey");
            // M5 review: the OTP/action-code pepper must be its own secret in Production, not derived from the JWT key.
            Required("Auth:CodePepper");
            // p10 m4 (T5-6): without a persisted key ring every restart/redeploy makes data protected earlier unreadable.
            Required("DataProtection:KeysPath");
            if ((configuration["Uploads:SigningKey"]?.Length ?? 0) < MinimumSigningKeyLength)
            {
                problems.Add($"Uploads:SigningKey is required in Production, at least {MinimumSigningKeyLength} characters (set Uploads__SigningKey).");
            }

            var scanner = configuration["Scanner:Provider"];
            if (string.IsNullOrWhiteSpace(scanner) || string.Equals(scanner, "DevStub", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add("Scanner:Provider must be ClamAv in Production; the DevStub scanner is not a malware scanner (set Scanner__Provider).");
            }

            Sender("Email");
            Sender("Sms");
            Sender("Push");
            Storage();
        }
        else
        {
            Required("ConnectionStrings:Retention");
            PoolCap("ConnectionStrings:Retention");
            // The Worker sends email and push only when it hosts the notification dispatcher.
            var dispatcher = configuration["Notifications:DispatcherHost"];
            if (string.Equals(dispatcher, "Worker", StringComparison.OrdinalIgnoreCase))
            {
                Sender("Email");
                Sender("Push");
            }
        }

        return problems;
    }

    /// <summary>True when the connection string sets a positive pool maximum (<c>Maximum Pool Size</c> or <c>MaxPoolSize</c>).</summary>
    public static bool HasPoolCap(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        foreach (var part in connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            var name = pair[0].Trim().Replace(" ", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal);
            if (pair.Length == 2 && (name.Equals("MaximumPoolSize", StringComparison.OrdinalIgnoreCase) || name.Equals("MaxPoolSize", StringComparison.OrdinalIgnoreCase))
                && int.TryParse(pair[1].Trim(), out var size) && size > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Throws one <see cref="InvalidOperationException"/> listing all problems (setting names only).</summary>
    /// <summary>
    /// p11: the SMS values in force (the database row, which wins over the configuration after its first read) must pass the same Production
    /// rules as the configuration: not the free test sender or text, code length 6-8, a sender name when Msegat is the provider.
    /// Only when the SMS provider is a real one (a development sender is already refused by <see cref="Check"/>).
    /// </summary>
    public static IReadOnlyList<string> CheckEffectiveSms(SmsSettingsSnapshot sms, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(sms);
        ArgumentNullException.ThrowIfNull(configuration);
        var problems = new List<string>();
        var testOverride = TestSenderOverride(configuration);
        if (NonProductionProviders.Contains(configuration["Senders:Sms:Provider"]?.Trim().ToLowerInvariant() ?? ""))
        {
            return problems;
        }

        if (!string.Equals(sms.Provider, "Msegat", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("platform_settings.sms_provider must be Msegat in Production (change it on the SMS settings page).");
        }

        if (string.IsNullOrWhiteSpace(sms.SenderName) || !testOverride && string.Equals(sms.SenderName.Trim(), "auth-mseg", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("platform_settings.sms_sender_name must be the registered sender name, not empty and not the free test sender (auth-mseg).");
        }

        if (sms.OtpCodeLength < (testOverride ? 4 : 6) || sms.OtpCodeLength > 8)
        {
            problems.Add($"platform_settings.otp_code_length must be from {(testOverride ? 4 : 6)} to 8 in Production.");
        }

        if (!testOverride && (string.Equals(sms.OtpTemplateAr.Trim(), "Pin Code is: {code}", StringComparison.OrdinalIgnoreCase)
            || string.Equals(sms.OtpTemplateEn.Trim(), "Pin Code is: {code}", StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add("platform_settings otp templates must not be the free-test text (Pin Code is: {code}) in Production.");
        }

        return problems;
    }

    public static void EnsureValid(IConfiguration configuration, bool isProduction, StartupHost host)
    {
        var problems = Check(configuration, isProduction, host);
        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"Production configuration is not valid ({host}):{Environment.NewLine}- " + string.Join(Environment.NewLine + "- ", problems));
        }
    }

    /// <summary>Scalar and the OpenAPI document: <c>ApiDocs:Enabled</c>, but always off in Production.</summary>
    public static bool ApiDocsEnabled(IConfiguration configuration, bool isProduction)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return !isProduction && bool.TryParse(configuration["ApiDocs:Enabled"], out var enabled) && enabled;
    }
}
