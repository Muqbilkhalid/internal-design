using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// p11 M1 t2: the audit log accepts the entity type <c>PLATFORM_SETTINGS</c> (SMS and security settings changes, test sends).
/// Only the CHECK constraint changes; no grants are needed.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261229020000_P11AuditPlatformSettings")]
public sealed class P11AuditPlatformSettings : Migration
{
    private const string Old = "'USER','FREELANCER_PROFILE','ROLE_GRANT','CATALOG_SERVICE','PROPERTY_TYPE','DESIGN_STYLE','SPACE_TYPE','CITY','PROJECT','PROJECT_SERVICE','CHAT_MESSAGE','RATING','RETENTION_POLICY'";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql($"""
            ALTER TABLE app.audit_log DROP CONSTRAINT ck_audit_log__entity_type;
            ALTER TABLE app.audit_log ADD CONSTRAINT ck_audit_log__entity_type CHECK (entity_type IN ({Old},'PLATFORM_SETTINGS'));
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql($"""
            -- fails by design when PLATFORM_SETTINGS audit rows exist (the audit log is append-only)
            ALTER TABLE app.audit_log DROP CONSTRAINT ck_audit_log__entity_type;
            ALTER TABLE app.audit_log ADD CONSTRAINT ck_audit_log__entity_type CHECK (entity_type IN ({Old}));
            """);
    }
}
