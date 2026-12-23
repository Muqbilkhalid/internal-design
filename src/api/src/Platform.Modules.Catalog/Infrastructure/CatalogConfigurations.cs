using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Platform.Modules.Catalog.Domain;

namespace Platform.Modules.Catalog.Infrastructure;

internal sealed class CatalogServiceItemConfiguration : IEntityTypeConfiguration<CatalogServiceItem>
{
    public void Configure(EntityTypeBuilder<CatalogServiceItem> builder)
    {
        builder.ToTable("catalog_services", t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
    }
}

internal abstract class LookupConfiguration<T>(string table) : IEntityTypeConfiguration<T>
    where T : LookupItem
{
    public void Configure(EntityTypeBuilder<T> builder)
    {
        builder.ToTable(table, t => t.ExcludeFromMigrations());
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
    }
}

internal sealed class PropertyTypeConfiguration() : LookupConfiguration<PropertyType>("property_types");

internal sealed class DesignStyleConfiguration() : LookupConfiguration<DesignStyle>("design_styles");

internal sealed class SpaceTypeConfiguration() : LookupConfiguration<SpaceType>("space_types");

internal sealed class CityConfiguration() : LookupConfiguration<City>("cities");
