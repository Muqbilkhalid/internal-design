using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B1 M1 t5: DBA findings P3M1-2, P3M1-4 and P3M1-5 (docs/database/reviews/2026-12-19-p3-m1-migrations.md).
/// P3M1-2: the database enforces an upper-cased normalized email (the unique index is then case-insensitive).
/// The same check on normalized_user_name is not added: user_name is the user id (no PII) and seeds/tests write it in lower case.
/// P3M1-4: several logins per provider per user are allowed (decision, no index). P3M1-5: redundant index dropped; dsr_app can no longer DELETE users (they are anonymized).
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261219030000_P3M1Fixes")]
public sealed class P3M1Fixes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            ALTER TABLE app.users ADD CONSTRAINT ck_users__normalized_email_upper
                CHECK (normalized_email IS NULL OR normalized_email = upper(normalized_email));
            ALTER TABLE app.users ADD CONSTRAINT ck_users__email_pair
                CHECK ((email IS NULL) = (normalized_email IS NULL));
            DROP INDEX app.ix_otp_requests__user;
            REVOKE DELETE ON app.users FROM dsr_app;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            GRANT DELETE ON app.users TO dsr_app;
            CREATE INDEX ix_otp_requests__user ON app.otp_requests (user_id);
            ALTER TABLE app.users DROP CONSTRAINT ck_users__email_pair;
            ALTER TABLE app.users DROP CONSTRAINT ck_users__normalized_email_upper;
            """);
    }
}
