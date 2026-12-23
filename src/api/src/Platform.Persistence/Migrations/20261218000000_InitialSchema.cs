using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// The whole ERD v1.1 schema (50 tables incl. the history table), triggers, purge procedure, grants and seed data.
/// The DDL lives in the embedded scripts under <c>Sql/</c> (run in file-name order) and runs as <c>dsr_owner</c> through
/// <c>dsr_migrator</c>.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261218000000_InitialSchema")]
public sealed class InitialSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        foreach (var script in SqlScripts.InOrder())
        {
            migrationBuilder.Sql(script);
        }
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            DO $$
            DECLARE r record;
            BEGIN
                FOR r IN SELECT tablename FROM pg_tables WHERE schemaname = 'app' AND tablename <> '__ef_migrations_history' LOOP
                    EXECUTE format('DROP TABLE IF EXISTS app.%I CASCADE', r.tablename);
                END LOOP;
                FOR r IN SELECT p.oid::regprocedure AS sig FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'app' LOOP
                    EXECUTE 'DROP FUNCTION IF EXISTS ' || r.sig || ' CASCADE';
                END LOOP;
            END $$;
            """);
    }
}
