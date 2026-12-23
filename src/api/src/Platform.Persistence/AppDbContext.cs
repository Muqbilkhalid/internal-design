using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace Platform.Persistence;

/// <summary>The module assemblies whose <c>IEntityTypeConfiguration</c> classes build the model.</summary>
public sealed record ModelAssemblies(IReadOnlyList<Assembly> Items);

/// <summary>
/// The unit of work. Modules own their entities and configurations; this context applies the configurations found in
/// the registered module assemblies. The schema itself is owned by the SQL migration, so entities are mapped with
/// <c>ExcludeFromMigrations()</c>.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options, ModelAssemblies? modelAssemblies = null) : DbContext(options)
{
    public const string DefaultSchema = "app";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(DefaultSchema);
        foreach (var assembly in modelAssemblies?.Items ?? [])
        {
            modelBuilder.ApplyConfigurationsFromAssembly(assembly);
        }

        base.OnModelCreating(modelBuilder);
    }
}
