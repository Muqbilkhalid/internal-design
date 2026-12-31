using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// p11 M1 t4 (CR-3): a refresh token can be revoked because the account was locked after too many wrong codes (<c>LOCKED</c>).
/// Only the CHECK constraint changes; no grants are needed.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261229040000_P11LockRevokedReason")]
public sealed class P11LockRevokedReason : Migration
{
    private const string Old = "'ROTATED','LOGOUT','REUSE_DETECTED','PASSWORD_CHANGED','DEACTIVATED','ACCOUNT_DELETED','ADMIN'";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql($"""
            ALTER TABLE app.refresh_tokens DROP CONSTRAINT ck_refresh_tokens__revoked_reason;
            ALTER TABLE app.refresh_tokens ADD CONSTRAINT ck_refresh_tokens__revoked_reason CHECK (revoked_reason IS NULL OR revoked_reason IN ({Old},'LOCKED'));
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql($"""
            UPDATE app.refresh_tokens SET revoked_reason = 'ADMIN' WHERE revoked_reason = 'LOCKED';
            ALTER TABLE app.refresh_tokens DROP CONSTRAINT ck_refresh_tokens__revoked_reason;
            ALTER TABLE app.refresh_tokens ADD CONSTRAINT ck_refresh_tokens__revoked_reason CHECK (revoked_reason IS NULL OR revoked_reason IN ({Old}));
            """);
    }
}
