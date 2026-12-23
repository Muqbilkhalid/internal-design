using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Platform.Modules.Files.Application;
using Platform.Modules.Files.Domain;
using Platform.Modules.Projects.Application;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Projects;

/// <summary>Entry point of the Projects module: the client's projects, services, references and their entity configurations.</summary>
public static class ProjectsModule
{
    public static Assembly Assembly => typeof(ProjectsModule).Assembly;

    public static IServiceCollection AddProjectsModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ProjectsService>();
        services.AddScoped<IdempotencyService>();
        services.AddScoped<IFileAccessRule, ProjectFileAccessRule>();
        return services;
    }
}

/// <summary>The owner client may read the files attached to their project (the uploader and admins are handled by the file service).</summary>
internal sealed class ProjectFileAccessRule(AppDbContext db) : IFileAccessRule
{
    public async Task<bool> CanReadAsync(CurrentUser user, FileRecord file, CancellationToken cancellationToken)
        => file.ProjectId is { } projectId
           && file.Purpose != FilePurposes.ChatAttachment   // chat files follow the chat rule (hidden messages): ChatAttachmentFileAccessRule
           && file.Purpose != FilePurposes.Deliverable  // B3-BUG-01: deliverables follow the round rule (DeliverableFileAccessRule): hidden while the round is DRAFT
           && await db.Set<Project>().AnyAsync(p => p.Id == projectId && p.ClientId == user.Id, cancellationToken);
}

internal sealed class ProjectChatActivityConfiguration : IEntityTypeConfiguration<ProjectChatActivity>
{
    public void Configure(EntityTypeBuilder<ProjectChatActivity> builder)
    {
        builder.HasNoKey();
        builder.ToView("conversations");
    }
}

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("projects", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property<uint>("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        // generated column: app.normalize_search(title), searched with ILIKE
        builder.Property<string>("title_search").HasComputedColumnSql("app.normalize_search(title)", stored: true);
    }
}

internal sealed class ProjectSpaceConfiguration : IEntityTypeConfiguration<ProjectSpace>
{
    public void Configure(EntityTypeBuilder<ProjectSpace> builder)
    {
        builder.ToTable("project_spaces", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class ProjectStyleConfiguration : IEntityTypeConfiguration<ProjectStyle>
{
    public void Configure(EntityTypeBuilder<ProjectStyle> builder)
    {
        builder.ToTable("project_styles", t => t.ExcludeFromMigrations());
        builder.HasKey(x => new { x.ProjectId, x.DesignStyleId });
        builder.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class ProjectReferenceConfiguration : IEntityTypeConfiguration<ProjectReference>
{
    public void Configure(EntityTypeBuilder<ProjectReference> builder)
    {
        builder.ToTable("project_references", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ProjectServiceItem>().WithMany().HasForeignKey(x => x.ProjectServiceId).OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>Model-only relations that give EF the insert / delete order (the real foreign keys are in the database).</summary>
internal sealed class ProjectServiceRelationsConfiguration : IEntityTypeConfiguration<ProjectServiceItem>
{
    public void Configure(EntityTypeBuilder<ProjectServiceItem> builder)
        => builder.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.NoAction);
}

internal sealed class ServiceHistoryRelationsConfiguration : IEntityTypeConfiguration<ServiceStatusHistory>
{
    public void Configure(EntityTypeBuilder<ServiceStatusHistory> builder)
        => builder.HasOne<ProjectServiceItem>().WithMany().HasForeignKey(x => x.ProjectServiceId).OnDelete(DeleteBehavior.NoAction);
}

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_keys", t => t.ExcludeFromMigrations());
        builder.HasKey(x => new { x.UserId, x.IdempotencyKey });
    }
}
