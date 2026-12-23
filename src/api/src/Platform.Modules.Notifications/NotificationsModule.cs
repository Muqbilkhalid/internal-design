using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Platform.Modules.Chat.Application;
using Platform.Modules.Notifications.Application;
using Platform.Modules.Notifications.Domain;
using Platform.Modules.Workflow.Application;
using Platform.Persistence;

namespace Platform.Modules.Notifications;

/// <summary>Entry point of the Notifications module: the N-01..N-22 engine, the inbox, push tokens and preferences (FR-57..FR-60).</summary>
public static class NotificationsModule
{
    public static Assembly Assembly => typeof(NotificationsModule).Assembly;

    public static IServiceCollection AddNotificationsModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<INotificationRealtime, NoOpNotificationRealtime>();   // the API replaces it with the SignalR one
        services.AddScoped<NotificationRenderer>();
        services.AddScoped<NotificationDispatcher>();
        services.AddScoped<NotificationService>();
        services.AddSingleton<ReminderOptions>();
        services.AddScoped<ReminderJobs>();
        services.AddSingleton<NotificationChatEvents>();
        return services;
    }
}

/// <summary>N-19: a chat message goes into the outbox after it was saved (the chat is already committed, so this is a separate small write).</summary>
public sealed class NotificationChatEvents(IServiceScopeFactory scopes, ILogger<NotificationChatEvents> logger) : IChatEvents
{
    public async Task MessageCreatedAsync(ChatMessageCreated message, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            db.Set<OutboxMessage>().Add(new OutboxMessage
            {
                Id = Guid.CreateVersion7(),
                EventCode = "N-19",
                AggregateType = "CHAT_MESSAGE",
                AggregateId = message.MessageId,
                Payload = JsonSerializer.Serialize(new Dictionary<string, string>
                {
                    ["projectId"] = message.ProjectId.ToString(),
                    ["messageId"] = message.MessageId.ToString(),
                    ["actorUserId"] = message.SenderUserId.ToString(),
                    ["actorRole"] = message.SenderRole,
                }),
                OccurredAt = now,
                NextAttemptAt = now,
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not queue the chat notification of message {MessageId}", message.MessageId);   // a failure never fails the message
        }
    }

    public Task MessageHiddenAsync(ChatMessageHidden message, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task MessagesReadAsync(ChatMessagesRead read, CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Params).HasColumnType("jsonb");
    }
}

internal sealed class NotificationDispatchConfiguration : IEntityTypeConfiguration<NotificationDispatch>
{
    public void Configure(EntityTypeBuilder<NotificationDispatch> builder)
    {
        builder.ToTable("notification_dispatches", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
    }
}

internal sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("notification_preferences", t => t.ExcludeFromMigrations());
        builder.HasKey(x => new { x.UserId, x.Category, x.Channel });
    }
}

internal sealed class UserDeviceConfiguration : IEntityTypeConfiguration<UserDevice>
{
    public void Configure(EntityTypeBuilder<UserDevice> builder)
    {
        builder.ToTable("user_devices", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
    }
}
