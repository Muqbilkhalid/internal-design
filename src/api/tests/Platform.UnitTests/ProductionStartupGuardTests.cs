using Microsoft.Extensions.Configuration;
using Platform.Persistence;

namespace Platform.UnitTests;

/// <summary>B5 M1: the Production start-up rules of the API and the Worker (one test per rule). Values here are throw-away test strings.</summary>
public class ProductionStartupGuardTests
{
    private static Dictionary<string, string?> ValidApi() => new()
    {
        ["ConnectionStrings:Default"] = "Host=x;Database=x;Maximum Pool Size=20;Timeout=15",
        ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.5",
        ["Jwt:PrivateKey"] = "test-key",
        ["Auth:CodePepper"] = "test-pepper",
        ["DataProtection:KeysPath"] = "/var/lib/masar/dp-keys",
        ["Uploads:SigningKey"] = new string('k', 32),
        ["Scanner:Provider"] = "ClamAv",
        ["Senders:Email:Provider"] = "Smtp",
        ["Senders:Email:Smtp:Host"] = "smtp.example.test",
        ["Senders:Email:Smtp:FromAddress"] = "no-reply@example.test",
        ["Senders:Sms:Provider"] = "Msegat",
        ["Senders:Sms:Msegat:UserName"] = "u",
        ["Senders:Sms:Msegat:ApiKey"] = "k",
        ["Senders:Sms:Msegat:Sender"] = "Masar",
        ["Sms:OtpCodeLength"] = "6",
        ["Senders:Push:Provider"] = "Fcm",
        ["Senders:Push:Fcm:CredentialsJson"] = "{}",
    };

    private static Dictionary<string, string?> WithWorkerDispatcher()
    {
        var v = ValidWorker();
        v["Notifications:DispatcherHost"] = "Worker";
        v["Senders:Email:Provider"] = "Smtp";
        v["Senders:Email:Smtp:Host"] = "smtp.example.test";
        v["Senders:Email:Smtp:FromAddress"] = "no-reply@example.test";
        v["Senders:Push:Provider"] = "Fcm";
        v["Senders:Push:Fcm:CredentialsJson"] = "{}";
        return v;
    }

    private static Dictionary<string, string?> ValidWorker() => new()
    {
        ["ConnectionStrings:Default"] = "Host=x;Database=x;Maximum Pool Size=20;Timeout=15",
        ["ConnectionStrings:Retention"] = "Host=x;Database=x;Maximum Pool Size=5",
    };

    private static IConfiguration Config(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static IReadOnlyList<string> Api(Dictionary<string, string?> v, bool production = true) => ProductionStartupGuard.Check(Config(v), production, StartupHost.Api);

    private static IReadOnlyList<string> Worker(Dictionary<string, string?> v, bool production = true) => ProductionStartupGuard.Check(Config(v), production, StartupHost.Worker);

    [Fact]
    public void A_complete_production_config_has_no_problems()
    {
        Assert.Empty(Api(ValidApi()));
        Assert.Empty(Worker(ValidWorker()));
    }

    [Fact]
    public void Other_environments_are_not_checked()
    {
        Assert.Empty(Api([], production: false));
        Assert.Empty(Worker([], production: false));
    }

    [Theory]
    [InlineData("ConnectionStrings:Default")]
    [InlineData("Jwt:PrivateKey")]
    [InlineData("Auth:CodePepper")]
    [InlineData("Uploads:SigningKey")]
    [InlineData("DataProtection:KeysPath")]
    public void The_api_refuses_a_missing_key_or_connection_string(string key)
    {
        var v = ValidApi();
        v.Remove(key);
        Assert.Contains(Api(v), p => p.StartsWith(key, StringComparison.Ordinal));
    }

    [Fact]
    public void Production_refuses_a_connection_string_without_a_pool_cap()
    {
        var v = ValidApi();
        v["ConnectionStrings:Default"] = "Host=x;Database=x";
        Assert.Contains(Api(v), p => p.Contains("Maximum Pool Size", StringComparison.Ordinal));
        var w = ValidWorker();
        w["ConnectionStrings:Retention"] = "Host=x;Maximum Pool Size=0";
        Assert.Contains(Worker(w), p => p.StartsWith("ConnectionStrings:Retention", StringComparison.Ordinal));
        Assert.True(ProductionStartupGuard.HasPoolCap("Host=x;MaxPoolSize=10"));
    }

    [Fact]
    public void The_api_refuses_missing_proxy_settings_unless_forwarding_is_switched_off()
    {
        var v = ValidApi();
        v.Remove("ForwardedHeaders:KnownProxies:0");
        Assert.Contains(Api(v), p => p.StartsWith("ForwardedHeaders", StringComparison.Ordinal));
        v["ForwardedHeaders:Enabled"] = "false";
        Assert.Empty(Api(v));
        v.Remove("ForwardedHeaders:Enabled");
        v["ForwardedHeaders:KnownNetworks:0"] = "10.0.0.0/24";
        Assert.Empty(Api(v));
    }

    [Fact]
    public void The_api_refuses_a_short_upload_signing_key()
    {
        var v = ValidApi();
        v["Uploads:SigningKey"] = new string('k', 31);
        Assert.Contains(Api(v), p => p.StartsWith("Uploads:SigningKey", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("DevStub")]
    [InlineData("devstub")]
    [InlineData("")]
    public void The_api_refuses_the_dev_scanner_or_no_scanner(string provider)
    {
        var v = ValidApi();
        v["Scanner:Provider"] = provider;
        Assert.Contains(Api(v), p => p.StartsWith("Scanner:Provider", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Email", "Dev")]
    [InlineData("Sms", "Dev")]
    [InlineData("Push", "dev")]
    [InlineData("Email", "")]
    [InlineData("Sms", "Fake")]
    public void The_api_refuses_dev_or_missing_senders(string kind, string provider)
    {
        var v = ValidApi();
        v[$"Senders:{kind}:Provider"] = provider;
        Assert.Contains(Api(v), p => p.StartsWith($"Senders:{kind}:Provider", StringComparison.Ordinal));
    }

    [Fact]
    public void The_api_refuses_an_unsupported_sms_provider()
    {
        var v = ValidApi();
        v["Senders:Sms:Provider"] = "Acme";
        Assert.Contains(Api(v), p => p.StartsWith("Senders:Sms:Provider is not supported", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Senders:Sms:Msegat:UserName")]
    [InlineData("Senders:Sms:Msegat:ApiKey")]
    [InlineData("Senders:Sms:Msegat:Sender")]
    public void The_api_requires_the_msegat_settings(string key)
    {
        var v = ValidApi();
        v.Remove(key);
        var problems = Api(v);
        Assert.Contains(problems, p => p.StartsWith(key, StringComparison.Ordinal));
        Assert.DoesNotContain(problems, p => p.Contains("=k", StringComparison.Ordinal));
    }

    [Fact]
    public void The_api_refuses_the_free_test_sender()
    {
        var v = ValidApi();
        v["Senders:Sms:Msegat:Sender"] = "Auth-Mseg";
        Assert.Contains(Api(v), p => p.StartsWith("Senders:Sms:Msegat:Sender is the free test sender", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("4")]
    [InlineData("5")]
    [InlineData("9")]
    [InlineData("abc")]
    public void The_api_refuses_a_short_or_bad_otp_code_length(string length)
    {
        var v = ValidApi();
        v["Sms:OtpCodeLength"] = length;
        Assert.Contains(Api(v), p => p.StartsWith("Sms:OtpCodeLength", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("6")]
    [InlineData("8")]
    [InlineData("")]
    public void The_api_accepts_a_production_otp_code_length(string length)
    {
        var v = ValidApi();
        v["Sms:OtpCodeLength"] = length;
        Assert.Empty(Api(v));
    }

    [Theory]
    [InlineData("AR")]
    [InlineData("EN")]
    public void The_api_refuses_the_free_test_otp_text(string language)
    {
        var v = ValidApi();
        v[$"Sms:Templates:Otp:{language}"] = "pin code is: {code}";
        Assert.Contains(Api(v), p => p.StartsWith($"Sms:Templates:Otp:{language}", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    public void Production_refuses_the_test_support_endpoint_in_the_api_and_the_worker(string enabled)
    {
        var a = ValidApi();
        a["TestSupport:Enabled"] = enabled;
        Assert.Single(Api(a), p => p.StartsWith("TestSupport:Enabled", StringComparison.Ordinal));
        var w = ValidWorker();
        w["TestSupport:Enabled"] = enabled;
        Assert.Single(Worker(w), p => p.StartsWith("TestSupport:Enabled", StringComparison.Ordinal));
        a["TestSupport:Enabled"] = "false";
        Assert.Empty(Api(a));
        Assert.Empty(Api(new Dictionary<string, string?>(ValidApi()) { ["TestSupport:Enabled"] = "true" }, production: false));
    }

    [Fact]
    public void The_api_defaults_are_refused_because_nothing_is_configured()
    {
        Assert.Equal(10, Api([]).Count);   // connection string, proxy settings, JWT key, code pepper, DP key folder, signing key, scanner, 3 senders
    }

    [Theory]
    [InlineData("ConnectionStrings:Default")]
    [InlineData("ConnectionStrings:Retention")]
    public void The_worker_refuses_a_missing_connection_string(string key)
    {
        var v = ValidWorker();
        v.Remove(key);
        Assert.Contains(Worker(v), p => p.StartsWith(key, StringComparison.Ordinal));
    }

    [Fact]
    public void The_worker_refuses_logging_senders_only_when_it_hosts_the_dispatcher()
    {
        Assert.Empty(Worker(ValidWorker()));   // the API hosts the dispatcher: the Worker sends nothing
        var v = ValidWorker();
        v["Notifications:DispatcherHost"] = "Worker";
        Assert.Equal(2, Worker(v).Count);   // email and push provider missing
        v["Senders:Email:Provider"] = "Smtp";
        v["Senders:Email:Smtp:Host"] = "smtp.example.test";
        v["Senders:Email:Smtp:FromAddress"] = "no-reply@example.test";
        v["Senders:Push:Provider"] = "Logging";
        Assert.Single(Worker(v), p => p.StartsWith("Senders:Push:Provider", StringComparison.Ordinal));
    }

    [Fact]
    public void The_worker_with_the_dispatcher_accepts_real_senders_and_checks_their_settings()
    {
        Assert.Empty(Worker(WithWorkerDispatcher()));
        var v = WithWorkerDispatcher();
        v.Remove("Senders:Email:Smtp:Host");
        v.Remove("Senders:Push:Fcm:CredentialsJson");
        var problems = Worker(v);
        Assert.Contains(problems, p => p.StartsWith("Senders:Email:Smtp:Host", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("Senders:Push:Fcm:CredentialsJson", StringComparison.Ordinal));
    }

    [Fact]
    public void Email_must_be_smtp_and_push_must_be_fcm()
    {
        var v = ValidApi();
        v["Senders:Email:Provider"] = "SendGrid";
        v["Senders:Push:Provider"] = "Apns";
        var problems = Api(v);
        Assert.Contains(problems, p => p.StartsWith("Senders:Email:Provider", StringComparison.Ordinal) && p.Contains("not supported"));
        Assert.Contains(problems, p => p.StartsWith("Senders:Push:Provider", StringComparison.Ordinal) && p.Contains("not supported"));
        v["Senders:Email:Provider"] = "smtp";   // case does not matter
        v["Senders:Push:Provider"] = "FCM";
        Assert.Empty(Api(v));
    }

    [Theory]
    [InlineData("Senders:Email:Smtp:Host")]
    [InlineData("Senders:Email:Smtp:FromAddress")]
    public void Smtp_needs_host_and_from_address(string key)
    {
        var v = ValidApi();
        v.Remove(key);
        Assert.Single(Api(v), p => p.StartsWith(key, StringComparison.Ordinal));
    }

    [Fact]
    public void Smtp_security_none_is_refused_and_a_username_needs_a_password()
    {
        var v = ValidApi();
        v["Senders:Email:Smtp:Security"] = "none";
        Assert.Single(Api(v), p => p.StartsWith("Senders:Email:Smtp:Security", StringComparison.Ordinal));
        v["Senders:Email:Smtp:Security"] = "SslOnConnect";
        Assert.Empty(Api(v));
        v["Senders:Email:Smtp:Username"] = "user";
        Assert.Single(Api(v), p => p.StartsWith("Senders:Email:Smtp:Password", StringComparison.Ordinal));
        v["Senders:Email:Smtp:Password"] = "x";
        Assert.Empty(Api(v));
    }

    [Fact]
    public void Fcm_needs_credentials_json_or_an_existing_file()
    {
        var v = ValidApi();
        v.Remove("Senders:Push:Fcm:CredentialsJson");
        Assert.Single(Api(v), p => p.Contains("Senders:Push:Fcm:CredentialsJson", StringComparison.Ordinal));
        v["Senders:Push:Fcm:CredentialsPath"] = Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid() + ".json");
        Assert.Single(Api(v), p => p.StartsWith("Senders:Push:Fcm:CredentialsPath", StringComparison.Ordinal));
        var file = Path.GetTempFileName();
        try
        {
            v["Senders:Push:Fcm:CredentialsPath"] = file;
            Assert.Empty(Api(v));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Fcm_validate_only_is_refused()
    {
        var v = ValidApi();
        v["Senders:Push:Fcm:ValidateOnly"] = "true";
        Assert.Single(Api(v), p => p.StartsWith("Senders:Push:Fcm:ValidateOnly", StringComparison.Ordinal));
        v["Senders:Push:Fcm:ValidateOnly"] = "false";
        Assert.Empty(Api(v));
    }

    [Fact]
    public void Storage_local_is_allowed_and_unknown_providers_are_refused()
    {
        var v = ValidApi();
        Assert.Empty(Api(v));   // not set = Local
        v["Storage:Provider"] = "Local";
        Assert.Empty(Api(v));
        v["Storage:Provider"] = "Azure";
        Assert.Single(Api(v), p => p.StartsWith("Storage:Provider", StringComparison.Ordinal));
    }

    [Fact]
    public void Storage_s3_needs_a_bucket_and_a_complete_key_pair()
    {
        var v = ValidApi();
        v["Storage:Provider"] = "S3";
        Assert.Single(Api(v), p => p.StartsWith("Storage:S3:Bucket", StringComparison.Ordinal));
        v["Storage:S3:Bucket"] = "b";
        Assert.Empty(Api(v));   // the instance role / default credential chain
        v["Storage:S3:AccessKey"] = "a";
        Assert.Single(Api(v), p => p.StartsWith("Storage:S3:AccessKey", StringComparison.Ordinal));
        v.Remove("Storage:S3:AccessKey");
        v["Storage:S3:SecretKey"] = "s";
        Assert.Single(Api(v), p => p.StartsWith("Storage:S3:AccessKey", StringComparison.Ordinal));
        v["Storage:S3:AccessKey"] = "a";
        Assert.Empty(Api(v));
        v["Storage:S3:ServiceUrl"] = "not a url";
        Assert.Single(Api(v), p => p.StartsWith("Storage:S3:ServiceUrl", StringComparison.Ordinal));
    }

    [Fact]
    public void Messages_never_contain_setting_values()
    {
        var v = ValidApi();
        v["Storage:Provider"] = "S3";
        v["Storage:S3:SecretKey"] = "VALUE-SECRET-1";
        v["Senders:Email:Smtp:Username"] = "VALUE-USER-2";
        v["Senders:Push:Fcm:ValidateOnly"] = "true";
        v["Senders:Push:Fcm:CredentialsJson"] = "VALUE-JSON-3";
        var text = string.Join("\n", Api(v));
        Assert.DoesNotContain("VALUE-", text);
    }

    [Fact]
    public void EnsureValid_throws_one_error_that_names_the_settings_but_not_their_values()
    {
        var v = ValidApi();
        v["Uploads:SigningKey"] = "short-secret-value";
        v["Scanner:Provider"] = "DevStub";
        var ex = Assert.Throws<InvalidOperationException>(() => ProductionStartupGuard.EnsureValid(Config(v), true, StartupHost.Api));
        Assert.Contains("Uploads:SigningKey", ex.Message);
        Assert.Contains("Scanner:Provider", ex.Message);
        Assert.DoesNotContain("short-secret-value", ex.Message);
        ProductionStartupGuard.EnsureValid(Config(v), false, StartupHost.Api);   // not Production: no error
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void Api_docs_are_always_off_in_production(bool production, bool enabled, bool expected)
    {
        var config = Config(new() { ["ApiDocs:Enabled"] = enabled.ToString() });
        Assert.Equal(expected, ProductionStartupGuard.ApiDocsEnabled(config, production));
    }
}
