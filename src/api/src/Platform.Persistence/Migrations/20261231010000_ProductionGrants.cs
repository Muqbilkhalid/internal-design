using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// p10 R1 m4 step A (DBA review 2026-12-29-r1-m3, M3-5): the grants hardening of <c>infra/db/fix-grants-p8m2.sql</c>
/// as an idempotent migration, so a fresh server is hardened by the normal deploy (no manual SQL step).
/// Runs as dsr_owner (dsr_migrator's default role). Safe on databases where the script was already applied.
/// Not covered here: <c>ALTER ROLE dsr_app CONNECTION LIMIT 60</c> needs CREATEROLE; the VPS init script
/// (<c>infra/vps/postgres/init/10-roles-and-database.sh</c>) sets it and <c>infra/db/check-grants.sql</c> checks it.
/// Down is a no-op on purpose: rolling back code must never loosen the grants again.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261231010000_ProductionGrants")]
public sealed class ProductionGrants : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            -- G1 PUBLIC has no rights on schema public (pg_trgm lives there: the app roles get USAGE by name).
            GRANT USAGE ON SCHEMA public TO dsr_app, dsr_retention, dsr_migrator;
            REVOKE ALL ON SCHEMA public FROM PUBLIC;

            -- G2 DELETE that dsr_app never uses (catalog rows are deactivated; only the Worker purges, as dsr_retention).
            REVOKE DELETE ON app.catalog_services, app.cities, app.design_styles, app.property_types, app.space_types,
              app.organizations, app.memberships, app.role_grants, app.freelancer_profiles, app.conversations,
              app.chat_read_markers, app.info_request_attachments, app.service_reminders, app.draft_purge_notices,
              app.notification_dispatches
              FROM dsr_app;
            -- SEC-02: account deletion deletes these rows, so dsr_app keeps DELETE here.
            GRANT DELETE ON app.user_claims, app.user_tokens TO dsr_app;
            -- P11-DB-1: platform_settings is read and updated, never deleted.
            REVOKE DELETE ON app.platform_settings FROM dsr_app;

            -- G3 Future tables: dsr_app gets SELECT only by default; dsr_retention nothing (grant per table in the migration).
            ALTER DEFAULT PRIVILEGES FOR ROLE dsr_owner IN SCHEMA app REVOKE INSERT, UPDATE, DELETE ON TABLES FROM dsr_app;
            ALTER DEFAULT PRIVILEGES FOR ROLE dsr_owner IN SCHEMA app GRANT SELECT ON TABLES TO dsr_app;
            ALTER DEFAULT PRIVILEGES FOR ROLE dsr_owner IN SCHEMA app REVOKE ALL ON TABLES FROM dsr_retention;

            -- G4 Role attributes are only verified (changing them needs a superuser): fail the migration if wrong.
            DO $$ BEGIN
              IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname IN ('dsr_app','dsr_retention','dsr_migrator','dsr_owner')
                         AND (rolsuper OR rolcreatedb OR rolcreaterole OR rolbypassrls OR rolreplication)) THEN
                RAISE EXCEPTION 'a dsr_* role has a forbidden attribute (superuser, createdb, createrole, bypassrls, replication)';
              END IF;
            END $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Intentionally empty: the hardening stays when older code is rolled back (fix-grants-p8m2.sql was never undone either).
        ArgumentNullException.ThrowIfNull(migrationBuilder);
    }
}
