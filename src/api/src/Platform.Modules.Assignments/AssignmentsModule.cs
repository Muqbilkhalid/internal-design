using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Platform.Modules.Assignments.Application;
using Platform.Modules.Assignments.Domain;
using Platform.Modules.Files.Application;
using Platform.Modules.Files.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Assignments;

/// <summary>Entry point of the Assignments module: the workflow actions (assign, accept, decline, hold, resume, cancel, reassign), candidates and timelines.</summary>
public static class AssignmentsModule
{
    public static Assembly Assembly => typeof(AssignmentsModule).Assembly;

    public static IServiceCollection AddAssignmentsModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ServiceWorkflowService>();
        services.AddScoped<TimelineService>();
        services.AddScoped<RatingService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<AdminSearchService>();
        services.AddScoped<IFileAccessRule, AssignedFreelancerFileAccessRule>();
        services.AddScoped<IFileAccessRule, DeliverableFileAccessRule>();
        return services;
    }
}

/// <summary>
/// The client of a project reads the deliverable files of a round that was delivered (a DRAFT round is the freelancer's private work);
/// the freelancer who uploaded a file reads it through the uploader rule of <see cref="FileService"/>, also after a reassignment.
/// </summary>
internal sealed class DeliverableFileAccessRule(AppDbContext db) : IFileAccessRule
{
    public async Task<bool> CanReadAsync(CurrentUser user, FileRecord file, CancellationToken cancellationToken)
    {
        if (file.Purpose != FilePurposes.Deliverable || file.ProjectId is not { } projectId)
        {
            return false;
        }

        var ownsProject = await db.Set<Platform.Modules.Projects.Domain.Project>().AnyAsync(p => p.Id == projectId && p.ClientId == user.Id, cancellationToken);
        return ownsProject && await (from d in db.Set<Deliverable>()
                                     join r in db.Set<DeliveryRound>() on d.DeliveryRoundId equals r.Id
                                     where d.FileId == file.Id && r.Status != DeliveryRoundStatuses.Draft
                                     select d.Id).AnyAsync(cancellationToken);
    }
}

internal sealed class DeliveryRoundConfiguration : IEntityTypeConfiguration<DeliveryRound>
{
    public void Configure(EntityTypeBuilder<DeliveryRound> builder)
    {
        builder.ToTable("delivery_rounds", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasOne<ProjectServiceItem>().WithMany().HasForeignKey(x => x.ProjectServiceId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class DeliverableConfiguration : IEntityTypeConfiguration<Deliverable>
{
    public void Configure(EntityTypeBuilder<Deliverable> builder)
    {
        builder.ToTable("deliverables", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasOne<DeliveryRound>().WithMany().HasForeignKey(x => x.DeliveryRoundId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class ServiceInfoRequestConfiguration : IEntityTypeConfiguration<ServiceInfoRequest>
{
    public void Configure(EntityTypeBuilder<ServiceInfoRequest> builder)
    {
        builder.ToTable("service_info_requests", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasOne<ProjectServiceItem>().WithMany().HasForeignKey(x => x.ProjectServiceId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class InfoRequestAttachmentConfiguration : IEntityTypeConfiguration<InfoRequestAttachment>
{
    public void Configure(EntityTypeBuilder<InfoRequestAttachment> builder)
    {
        builder.ToTable("info_request_attachments", t => t.ExcludeFromMigrations());
        builder.HasKey(x => new { x.InfoRequestId, x.FileId });
        builder.HasOne<ServiceInfoRequest>().WithMany().HasForeignKey(x => x.InfoRequestId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class RatingConfiguration : IEntityTypeConfiguration<Rating>
{
    public void Configure(EntityTypeBuilder<Rating> builder)
    {
        builder.ToTable("ratings", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasOne<ProjectServiceItem>().WithMany().HasForeignKey(x => x.ProjectServiceId).OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>
/// An offered or assigned freelancer may read the files of the project (the client's references and designs). Access ends as soon as
/// the service is declined, reassigned or cancelled (BR-18): <c>current_freelancer_id</c> is the only source.
/// </summary>
internal sealed class AssignedFreelancerFileAccessRule(AppDbContext db) : IFileAccessRule
{
    public async Task<bool> CanReadAsync(CurrentUser user, FileRecord file, CancellationToken cancellationToken)
        => user.IsInRole(Roles.Freelancer)
           && file.Purpose != FilePurposes.ChatAttachment   // chat files follow the chat rule (hidden messages, DA-02 cutoff): ChatAttachmentFileAccessRule
           && file.ProjectId is { } projectId
           && await db.Set<ProjectServiceItem>().AnyAsync(
               s => s.ProjectId == projectId && s.CurrentFreelancerId == user.Id && s.Status != ServiceStatuses.Cancelled, cancellationToken);
}

internal sealed class ServiceAssignmentConfiguration : IEntityTypeConfiguration<ServiceAssignment>
{
    public void Configure(EntityTypeBuilder<ServiceAssignment> builder)
    {
        builder.ToTable("service_assignments", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasOne<ProjectServiceItem>().WithMany().HasForeignKey(x => x.ProjectServiceId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class AssignmentHistoryConfiguration : IEntityTypeConfiguration<AssignmentHistory>
{
    public void Configure(EntityTypeBuilder<AssignmentHistory> builder)
    {
        builder.ToTable("assignment_history", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Seq).ValueGeneratedOnAdd();
        // model-only relations: the real foreign keys are in the database; they give EF the insert order
        builder.HasOne<ServiceAssignment>().WithMany().HasForeignKey(x => x.AssignmentId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ServiceStatusHistory>().WithMany().HasForeignKey(x => x.StatusHistoryId).OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>The status-history row refers to the assignment it belongs to, so the assignment is inserted first.</summary>
internal sealed class StatusHistoryAssignmentRelationConfiguration : IEntityTypeConfiguration<ServiceStatusHistory>
{
    public void Configure(EntityTypeBuilder<ServiceStatusHistory> builder)
        => builder.HasOne<ServiceAssignment>().WithMany().HasForeignKey(x => x.AssignmentId).OnDelete(DeleteBehavior.NoAction);
}
