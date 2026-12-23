using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Platform.Modules.Assignments.Domain;

namespace Platform.Modules.Assignments;

internal sealed class ServiceStatusCountConfiguration : IEntityTypeConfiguration<ServiceStatusCount>
{
    public void Configure(EntityTypeBuilder<ServiceStatusCount> builder)
    {
        builder.HasNoKey();
        builder.ToView("service_status_counts");   // a table owned by migration B4AdminAggregates; mapped read-only
    }
}

internal sealed class ClientWaitServiceConfiguration : IEntityTypeConfiguration<ClientWaitService>
{
    public void Configure(EntityTypeBuilder<ClientWaitService> builder)
    {
        builder.HasNoKey();
        builder.ToView("client_wait_services");   // a table owned by migration B4AdminAggregates; mapped read-only
    }
}
