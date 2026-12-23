using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using Platform.Persistence;

namespace Platform.Api.Health;

/// <summary>Readiness: opens a connection with the app role and runs <c>select 1</c>. Details are not exposed.</summary>
public sealed class NpgsqlReadinessCheck(IConfiguration configuration, ILogger<NpgsqlReadinessCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var connectionString = configuration.GetConnectionString(PersistenceServiceCollectionExtensions.AppConnectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return HealthCheckResult.Unhealthy("Database connection string is not configured.");
        }

        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("select 1", connection);
            await command.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or TimeoutException)
        {
            logger.LogWarning(ex, "Readiness check failed: database is not reachable");
            return HealthCheckResult.Unhealthy("Database is not reachable.");
        }
    }
}
