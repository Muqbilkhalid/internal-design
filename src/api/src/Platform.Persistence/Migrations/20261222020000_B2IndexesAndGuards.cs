using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// DBA review p5 M2 (2026-12-21-p5-m2.md): P5M2-1 queue index, P5M2-2 list indexes, P5M2-4 trigram indexes on references,
/// P5M2-5 decline-reason minimum, P5M2-7 narrower grants for <c>dsr_app</c>. Nothing in the code updates
/// <c>idempotency_keys</c> or deletes <c>service_assignments</c> (the project purge runs as <c>dsr_retention</c>, which keeps its DELETE).
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261222020000_B2IndexesAndGuards")]
public sealed class B2IndexesAndGuards : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            CREATE INDEX ix_project_services__queue_all ON app.project_services (status_changed_at, id)
                WHERE status IN ('SUBMITTED','PENDING_ACCEPTANCE','ON_HOLD');
            CREATE INDEX ix_project_services__list_changed ON app.project_services (status_changed_at, id) WHERE status <> 'DRAFT';
            CREATE INDEX ix_project_services__list_submitted ON app.project_services (submitted_at, id) WHERE status <> 'DRAFT';

            CREATE INDEX ix_project_services__reference_trgm ON app.project_services USING gin (reference public.gin_trgm_ops);
            CREATE INDEX ix_projects__reference_trgm ON app.projects USING gin (reference public.gin_trgm_ops);

            ALTER TABLE app.service_assignments ADD CONSTRAINT ck_service_assignments__decline_min
                CHECK (state <> 'DECLINED' OR char_length(btrim(decline_reason)) >= 10) NOT VALID;
            ALTER TABLE app.service_assignments VALIDATE CONSTRAINT ck_service_assignments__decline_min;

            REVOKE UPDATE ON app.idempotency_keys FROM dsr_app;
            REVOKE DELETE ON app.service_assignments FROM dsr_app;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            GRANT DELETE ON app.service_assignments TO dsr_app;
            GRANT UPDATE ON app.idempotency_keys TO dsr_app;
            ALTER TABLE app.service_assignments DROP CONSTRAINT ck_service_assignments__decline_min;
            DROP INDEX app.ix_projects__reference_trgm;
            DROP INDEX app.ix_project_services__reference_trgm;
            DROP INDEX app.ix_project_services__list_submitted;
            DROP INDEX app.ix_project_services__list_changed;
            DROP INDEX app.ix_project_services__queue_all;
            """);
    }
}
