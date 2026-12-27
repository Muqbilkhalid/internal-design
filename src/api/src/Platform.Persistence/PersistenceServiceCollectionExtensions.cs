using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Platform.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>Name of the connection string used at run time (login role <c>dsr_app</c>).</summary>
    public const string AppConnectionName = "Default";

    /// <summary>Connection string for migrations (login role <c>dsr_migrator</c>).</summary>
    public const string MigratorConnectionName = "Migrator";

    /// <summary>Connection string for the retention job (login role <c>dsr_retention</c>).</summary>
    public const string RetentionConnectionName = "Retention";

    /// <summary>
    /// Registers <see cref="AppDbContext"/> on PostgreSQL with snake_case names. The connection string comes only
    /// from user-secrets or environment variables (<c>ConnectionStrings__Default</c>), never from a file in git.
    /// <paramref name="moduleAssemblies"/> are the modules whose entity configurations build the model.
    /// </summary>
    public const int DefaultMaxPoolSize = 30;

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration, params Assembly[] moduleAssemblies)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddSingleton(new ModelAssemblies(moduleAssemblies));
        services.AddDbContext<AppDbContext>(options =>
        {
            var connectionString = configuration.GetConnectionString(AppConnectionName)
                ?? throw new InvalidOperationException(
                    $"Connection string '{AppConnectionName}' is not configured (use user-secrets or ConnectionStrings__{AppConnectionName}).");
            // PERF-02: development and staging get a pool cap when the string has none (Production is refused by ProductionStartupGuard).
            if (!ProductionStartupGuard.HasPoolCap(connectionString))
            {
                connectionString = connectionString.TrimEnd().TrimEnd(';') + ";Maximum Pool Size=" + DefaultMaxPoolSize;
            }

            options
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", AppDbContext.DefaultSchema))
                .UseSnakeCaseNamingConvention()
                .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
        });
        return services;
    }
}
