using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// p11 M1 t6 (DBA review 2026-12-29-p11-m1): P11-DB-7 ties the lock reason to the lock and keeps the lock times in
/// order; P11-DB-6 removes dsr_retention's SELECT on platform_settings (no purge job reads it). CHECKs are added
/// NOT VALID and then validated (P11-DB-5 pattern: short lock on app.users).
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261229050000_P11LockChecks")]
public sealed class P11LockChecks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            ALTER TABLE app.users
                ADD CONSTRAINT ck_users__lock_reason_with_lock CHECK ((lock_reason IS NULL) = (locked_until IS NULL)) NOT VALID,
                ADD CONSTRAINT ck_users__lock_times_order CHECK (locked_until IS NULL OR locked_until >= locked_at) NOT VALID;
            ALTER TABLE app.users VALIDATE CONSTRAINT ck_users__lock_reason_with_lock;
            ALTER TABLE app.users VALIDATE CONSTRAINT ck_users__lock_times_order;
            REVOKE ALL ON app.platform_settings FROM dsr_retention;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            ALTER TABLE app.users DROP CONSTRAINT IF EXISTS ck_users__lock_times_order;
            ALTER TABLE app.users DROP CONSTRAINT IF EXISTS ck_users__lock_reason_with_lock;
            GRANT SELECT ON app.platform_settings TO dsr_retention;
            """);
    }
}
