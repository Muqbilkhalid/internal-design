using Microsoft.Extensions.Configuration;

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

    /// <summary>Every problem found for the given settings (empty = fine). Only Production is checked.</summary>
    public static IReadOnlyList<string> Check(IConfiguration configuration, bool isProduction, StartupHost host)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var problems = new List<string>();
        if (!isProduction)
        {
            return problems;
        }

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
            var known = kind switch { "Email" => "smtp", "Push" => "fcm", _ => null };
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
            // TODO(m2): add the SMS provider's own settings once Msegat is built; until then any non-dev SMS provider name is accepted.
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
