using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Platform.Modules.Assignments.Application;

namespace Platform.IntegrationTests;

/// <summary>P5M5-2: a lost race on the database (unique violation, serialization failure, deadlock) is a 409, never a 500.</summary>
public class P5M5ConflictTests
{
    private static DbUpdateException Wrap(string sqlState)
    {
        return new DbUpdateException("save failed", new PostgresException("x", "ERROR", "ERROR", sqlState));
    }

    [Theory]
    [InlineData(PostgresErrorCodes.UniqueViolation)]
    [InlineData(PostgresErrorCodes.SerializationFailure)]
    [InlineData(PostgresErrorCodes.DeadlockDetected)]
    public void Lost_races_are_concurrency_conflicts(string sqlState)
        => Assert.True(ServiceWorkflowService.IsConcurrencyConflict(Wrap(sqlState)));

    [Theory]
    [InlineData(PostgresErrorCodes.CheckViolation)]
    [InlineData(PostgresErrorCodes.ForeignKeyViolation)]
    public void Other_database_errors_stay_unhandled(string sqlState)
        => Assert.False(ServiceWorkflowService.IsConcurrencyConflict(Wrap(sqlState)));

    [Fact]
    public void A_non_postgres_failure_is_not_a_conflict()
        => Assert.False(ServiceWorkflowService.IsConcurrencyConflict(new DbUpdateException("x", new InvalidOperationException())));
}
