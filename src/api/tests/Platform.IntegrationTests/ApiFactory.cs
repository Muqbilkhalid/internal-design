using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Platform.SharedKernel;

namespace Platform.IntegrationTests;

/// <summary>
/// Hosts the API in-process. Runs in the Development environment so the connection strings come from the API's
/// user-secrets (set by scripts/db-setup.ps1) or from ConnectionStrings__* environment variables, against the
/// local PostgreSQL (no Testcontainers: Docker is not available on this server). Emails and SMS are captured in
/// memory (<see cref="Emails"/>, <see cref="Texts"/>); the auth rate limits are raised so unrelated tests never hit
/// them (the rate-limit tests lower them again).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public ConcurrentQueue<EmailMessage> Emails { get; } = new();

    public ConcurrentQueue<SmsMessage> Texts { get; } = new();

    public const string GoogleWebClientId = "test-google-web.apps.test";
    public const string GoogleIosClientId = "test-google-ios.apps.test";
    public const string AppleServicesId = "sa.test.services";
    public const string AppleBundleId = "sa.test.app";

    /// <summary>Fake Google/Apple: signs ID tokens and publishes the keys (no network).</summary>
    public Platform.TestSupport.TestIdentityProvider Idp { get; } = new();

    /// <summary>The newest captured SMS to the number with the template, or null.</summary>
    public SmsMessage? LastSms(string to, string template)
        => Texts.Where(t => t.ToE164 == to && t.Template == template).LastOrDefault();

    /// <summary>The newest captured email to the address with the template, or null.</summary>
    public EmailMessage? LastEmail(string to, string template)
        => Emails.Where(e => string.Equals(e.To, to, StringComparison.OrdinalIgnoreCase) && e.Template == template).LastOrDefault();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Development");
        builder.UseSetting("RateLimiting:AuthPerIpPerWindow", "100000");
        builder.UseSetting("RateLimiting:AuthPerIdentifierPerWindow", "100000");
        builder.UseSetting("RateLimiting:WritePerUserPerWindow", "100000");
        builder.UseSetting("RateLimiting:ChatPerUserPerWindow", "100000");
        builder.UseSetting("RateLimiting:UploadPerUserPerWindow", "100000");
        builder.UseSetting("RateLimiting:SearchPerUserPerWindow", "100000");
        builder.UseSetting("Notifications:WorkerEnabled", "false");   // the notification tests run the dispatcher themselves
        builder.UseSetting("ExternalAuth:GoogleClientIds:0", GoogleWebClientId);
        builder.UseSetting("ExternalAuth:GoogleClientIds:1", GoogleIosClientId);
        builder.UseSetting("ExternalAuth:AppleClientIds:0", AppleServicesId);
        builder.UseSetting("ExternalAuth:AppleClientIds:1", AppleBundleId);
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<Platform.Modules.Identity.Application.IJwksProvider>(Idp);
            services.AddSingleton<IEmailSender>(new CapturingEmailSender(Emails));
            services.AddSingleton<ISmsSender>(new CapturingSmsSender(Texts));
            services.AddSingleton<IPushSender>(new CapturingPushSender(Pushes));
        });
    }

    /// <summary>Push messages "sent" by the notification dispatcher.</summary>
    public ConcurrentQueue<PushMessage> Pushes { get; } = new();

    private sealed class CapturingPushSender(ConcurrentQueue<PushMessage> queue) : IPushSender
    {
        public Task SendAsync(PushMessage message, CancellationToken cancellationToken)
        {
            queue.Enqueue(message);
            return Task.CompletedTask;
        }
    }

    private sealed class CapturingEmailSender(ConcurrentQueue<EmailMessage> queue) : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            queue.Enqueue(message);
            return Task.CompletedTask;
        }
    }

    private sealed class CapturingSmsSender(ConcurrentQueue<SmsMessage> queue) : ISmsSender
    {
        public Task SendAsync(SmsMessage message, CancellationToken cancellationToken)
        {
            queue.Enqueue(message);
            return Task.CompletedTask;
        }
    }
}
