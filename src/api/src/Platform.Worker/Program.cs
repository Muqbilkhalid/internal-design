using Platform.Modules.Notifications;
using Platform.Persistence;
using Platform.SharedKernel;
using Platform.Worker;

// Hosted services (Hangfire arrives with the cloud). The notification dispatcher and jobs run here only when
// Notifications:DispatcherHost = Worker (the API then registers nothing). The Worker needs ConnectionStrings:App (the app role) and
// ConnectionStrings:Retention (purge); set them through user-secrets or environment variables, never in files.
var builder = Host.CreateApplicationBuilder(args);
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
if (string.Equals(NotificationHostExtensions.SelectedHost(builder.Configuration), "Worker", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddNotificationsModule();
    builder.Services.AddSingleton<IEmailSender, LoggingSenders>();   // placeholders until the client's providers exist
    builder.Services.AddSingleton<IPushSender, LoggingSenders>();
    builder.Services.AddNotificationHost(builder.Configuration, "Worker");
}

await builder.Build().RunAsync();
