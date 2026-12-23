using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Platform.Modules.Workflow.Application;
using Platform.Modules.Workflow.Domain;

namespace Platform.Modules.Workflow;

/// <summary>Entry point of the Workflow module: services, their status history and the state machine.</summary>
public static class WorkflowModule
{
    public static Assembly Assembly => typeof(WorkflowModule).Assembly;

    public static IServiceCollection AddWorkflowModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ServiceStatusChanger>();
        services.AddScoped<Platform.SharedKernel.IDomainEvents, OutboxDomainEvents>();
        return services;
    }
}

internal sealed class ProjectServiceItemConfiguration : IEntityTypeConfiguration<ProjectServiceItem>
{
    public void Configure(EntityTypeBuilder<ProjectServiceItem> builder)
    {
        builder.ToTable("project_services", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        // optimistic concurrency on the row version (xmin): two changes to the same service cannot both win
        builder.Property<uint>("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
    }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Payload).HasColumnType("jsonb");
    }
}

internal sealed class ServiceStatusHistoryConfiguration : IEntityTypeConfiguration<ServiceStatusHistory>
{
    public void Configure(EntityTypeBuilder<ServiceStatusHistory> builder)
    {
        builder.ToTable("service_status_history", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Seq).ValueGeneratedOnAdd();   // GENERATED ALWAYS AS IDENTITY: left out of the INSERT
    }
}
