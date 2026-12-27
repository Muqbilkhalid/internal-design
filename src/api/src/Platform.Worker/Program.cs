using Platform.Modules.Notifications;
using Platform.Persistence;
using Platform.SharedKernel;
using Platform.Worker;

// Hosted services (Hangfire arrives with the cloud). The notification dispatcher and jobs run here only when
// Notifications:DispatcherHost = Worker (the API then registers nothing). The Worker needs ConnectionStrings:App (the app role) and
// ConnectionStrings:Retention (purge); set them through user-secrets or environment variables, never in files.
var builder = Host.CreateApplicationBuilder(args);
ProductionStartupGuard.EnsureValid(builder.Configuration, builder.Environment.IsProduction(), StartupHost.Worker);   // Production: connection strings and real senders
builder.Services.AddPersistence(
    builder.Configuration,
    Platform.Modules.Identity.IdentityModule.Assembly,
    Platform.Modules.Workflow.WorkflowModule.Assembly,
    Platform.Modules.Projects.ProjectsModule.Assembly,
    Platform.Modules.Chat.ChatModule.Assembly,
    NotificationsModule.Assembly);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<IdempotencyPurgeWorker>();
builder.Services.AddHostedService<NotificationRetentionWorker>();
// p8 M7: closes email sign-ups not verified within Auth:UnverifiedAccountDays (7)
builder.Services.Configure<Platform.Modules.Identity.Application.AuthOptions>(builder.Configuration.GetSection(Platform.Modules.Identity.Application.AuthOptions.SectionName));
builder.Services.AddScoped<Platform.Modules.Identity.Application.UnverifiedAccountCleaner>();
builder.Services.AddHostedService<UnverifiedAccountWorker>();
if (string.Equals(NotificationHostExtensions.SelectedHost(builder.Configuration), "Worker", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddNotificationsModule();
    if (Platform.Modules.Notifications.Senders.EmailSenderExtensions.UsesSmtp(builder.Configuration))   // Senders:Email:Provider = Smtp
        Platform.Modules.Notifications.Senders.EmailSenderExtensions.AddSmtpEmailSender(builder.Services,builder.Configuration, builder.Environment.IsProduction());
    else
        builder.Services.AddSingleton<IEmailSender, LoggingSenders>();   // placeholders until the client's providers exist
    if (Platform.Modules.Notifications.Senders.PushSenderExtensions.UsesFcm(builder.Configuration))   // Senders:Push:Provider = Fcm
        Platform.Modules.Notifications.Senders.PushSenderExtensions.AddFcmPushSender(builder.Services, builder.Configuration);
    else
        builder.Services.AddSingleton<IPushSender, LoggingSenders>();
    builder.Services.AddNotificationHost(builder.Configuration, "Worker");
}

await builder.Build().RunAsync();
