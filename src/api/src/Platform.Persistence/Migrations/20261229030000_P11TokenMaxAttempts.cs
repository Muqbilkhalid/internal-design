using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// p11 M1 t3 (CR-3): <c>user_action_tokens.max_attempts</c>, so the number of wrong tries of an email code is fixed when the code is created
/// (from the settings, default 3), like <c>otp_requests.max_attempts</c>. No grant is needed: <c>dsr_app</c> already has INSERT/UPDATE on the table.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261229030000_P11TokenMaxAttempts")]
public sealed class P11TokenMaxAttempts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            ALTER TABLE app.user_action_tokens
                ADD COLUMN max_attempts smallint NOT NULL DEFAULT 3,
                ADD CONSTRAINT ck_user_action_tokens__max_attempts CHECK (max_attempts BETWEEN 1 AND 10);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            ALTER TABLE app.user_action_tokens
                DROP CONSTRAINT ck_user_action_tokens__max_attempts,
                DROP COLUMN max_attempts;
            """);
    }
}
