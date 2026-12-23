using Microsoft.EntityFrameworkCore;

namespace Platform.Persistence;

/// <summary>Builds an <see cref="AppDbContext"/> for a given connection string (migrator, tools, tests).</summary>
public static class MigratorContextFactory
{
    /// <summary>Creates a context with the same options as the API (snake_case, history table in schema app).</summary>
    public static AppDbContext Create(string connectionString)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", AppDbContext.DefaultSchema))
            .UseSnakeCaseNamingConvention()
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning))
            .Options;
        return new AppDbContext(options);
    }
}
