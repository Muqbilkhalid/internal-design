using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Platform.Modules.Chat.Application;
using Platform.Modules.Chat.Domain;
using Platform.Modules.Files.Application;
using Platform.Modules.Files.Domain;
using Platform.SharedKernel;

namespace Platform.Modules.Chat;

/// <summary>Entry point of the Chat module: the project chat, its unread counters and the admin hide (FR-53..55).</summary>
public static class ChatModule
{
    public static Assembly Assembly => typeof(ChatModule).Assembly;

    public static IServiceCollection AddChatModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IChatEvents, NoOpChatEvents>();   // t2 (SignalR) and the notifications replace or extend this
        services.AddScoped<ChatAccessResolver>();
        services.AddScoped<ChatService>();
        services.AddScoped<Platform.Modules.Projects.Application.IProjectChatInfoProvider, ProjectChatInfoProvider>();
        services.AddScoped<IFileAccessRule, ChatAttachmentFileAccessRule>();
        return services;
    }
}

/// <summary>Participants read the attachments of the chat messages they may see (the sender reads their own through the uploader rule).</summary>
internal sealed class ChatAttachmentFileAccessRule(ChatAccessResolver access) : IFileAccessRule
{
    public Task<bool> CanReadAsync(CurrentUser user, FileRecord file, CancellationToken cancellationToken)
        => file.Purpose == FilePurposes.ChatAttachment ? access.CanReadAttachmentAsync(user, file.Id, cancellationToken) : Task.FromResult(false);
}

internal sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.ToTable("conversations", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasOne<Platform.Modules.Projects.Domain.Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("chat_messages", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class ChatMessageAttachmentConfiguration : IEntityTypeConfiguration<ChatMessageAttachment>
{
    public void Configure(EntityTypeBuilder<ChatMessageAttachment> builder)
    {
        builder.ToTable("chat_message_attachments", t => t.ExcludeFromMigrations());
        builder.HasKey(x => new { x.MessageId, x.FileId });
        builder.HasOne<ChatMessage>().WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class ChatReadMarkerConfiguration : IEntityTypeConfiguration<ChatReadMarker>
{
    public void Configure(EntityTypeBuilder<ChatReadMarker> builder)
    {
        builder.ToTable("chat_read_markers", t => t.ExcludeFromMigrations());
        builder.HasKey(x => new { x.ConversationId, x.UserId });
        builder.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.NoAction);
    }
}
