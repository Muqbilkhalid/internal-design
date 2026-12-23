using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Platform.Modules.Identity.Domain;

namespace Platform.Modules.Identity.Infrastructure;

internal sealed class FreelancerProfileConfiguration : IEntityTypeConfiguration<FreelancerProfile>
{
    public void Configure(EntityTypeBuilder<FreelancerProfile> builder)
    {
        builder.ToTable("freelancer_profiles", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.UserId).ValueGeneratedNever();
        builder.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class FreelancerWorkRoleConfiguration : IEntityTypeConfiguration<FreelancerWorkRole>
{
    public void Configure(EntityTypeBuilder<FreelancerWorkRole> builder)
    {
        builder.ToTable("freelancer_work_roles", t => t.ExcludeFromMigrations());
        builder.HasKey(x => new { x.FreelancerId, x.WorkRole });
        builder.HasOne<FreelancerProfile>().WithMany().HasForeignKey(x => x.FreelancerId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class FreelancerServiceLinkConfiguration : IEntityTypeConfiguration<FreelancerServiceLink>
{
    public void Configure(EntityTypeBuilder<FreelancerServiceLink> builder)
    {
        builder.ToTable("freelancer_services", t => t.ExcludeFromMigrations());
        builder.HasKey(x => new { x.FreelancerId, x.CatalogServiceId });
        builder.HasOne<FreelancerProfile>().WithMany().HasForeignKey(x => x.FreelancerId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class FreelancerCityLinkConfiguration : IEntityTypeConfiguration<FreelancerCityLink>
{
    public void Configure(EntityTypeBuilder<FreelancerCityLink> builder)
    {
        builder.ToTable("freelancer_cities", t => t.ExcludeFromMigrations());
        builder.HasKey(x => new { x.FreelancerId, x.CityId });
        builder.HasOne<FreelancerProfile>().WithMany().HasForeignKey(x => x.FreelancerId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class FreelancerRatingSummaryConfiguration : IEntityTypeConfiguration<FreelancerRatingSummary>
{
    public void Configure(EntityTypeBuilder<FreelancerRatingSummary> builder)
    {
        builder.HasNoKey();
        builder.ToView("freelancer_rating_summary");   // a table owned by migration B4SearchAndGuards; mapped read-only
    }
}

internal sealed class FreelancerWorkloadConfiguration : IEntityTypeConfiguration<FreelancerWorkload>
{
    public void Configure(EntityTypeBuilder<FreelancerWorkload> builder)
    {
        builder.HasNoKey();
        builder.ToView("freelancer_workload");   // a table owned by migration B4AdminAggregates; mapped read-only
    }
}

internal sealed class FreelancerOverviewConfiguration: IEntityTypeConfiguration<FreelancerOverview>
{
    public void Configure(EntityTypeBuilder<FreelancerOverview> builder)
    {
        builder.HasNoKey();
        builder.ToView("v_freelancer_overview");
    }
}
