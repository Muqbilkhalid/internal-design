using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B2 (p5 M1 t1). The projects, services, references, files, assignments and history tables already exist from
/// <c>InitialSchema</c> (ERD v1.1), so this migration only adds what the B2 code needs:
/// (1) <c>project_services.created_at / created_by</c> (architecture 11.6 M-1: entering DRAFT writes no history row, so the
/// creation is recorded on the service itself);
/// (2) <c>idempotency_keys</c> for the <c>Idempotency-Key</c> header (architecture 11.5.1: stored 24 h per user; a replay returns
/// the stored response, the same key with another body gives 422 <c>idempotency_key_reused</c>).
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261222010000_B2ProjectsFoundation")]
public sealed class B2ProjectsFoundation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            ALTER TABLE app.project_services
                ADD COLUMN created_at timestamptz NOT NULL DEFAULT now(),
                ADD COLUMN created_by uuid;
            ALTER TABLE app.project_services
                ADD CONSTRAINT fk_project_services__created_by FOREIGN KEY (created_by) REFERENCES app.users (id);
            CREATE INDEX ix_project_services__created_by ON app.project_services (created_by) WHERE created_by IS NOT NULL;

            CREATE TABLE app.idempotency_keys (
                user_id uuid NOT NULL,
                idempotency_key varchar(100) NOT NULL,
                operation varchar(60) NOT NULL,
                request_hash bytea NOT NULL,
                response_status integer NOT NULL,
                response_body text,
                created_at timestamptz NOT NULL DEFAULT now(),
                CONSTRAINT pk_idempotency_keys PRIMARY KEY (user_id, idempotency_key),
                CONSTRAINT fk_idempotency_keys__user FOREIGN KEY (user_id) REFERENCES app.users (id),
                CONSTRAINT ck_idempotency_keys__hash CHECK (octet_length(request_hash) = 32),
                CONSTRAINT ck_idempotency_keys__status CHECK (response_status BETWEEN 200 AND 299)
            );
            CREATE INDEX ix_idempotency_keys__created ON app.idempotency_keys (created_at);
            GRANT SELECT, INSERT, UPDATE, DELETE ON app.idempotency_keys TO dsr_app;
            GRANT SELECT, DELETE ON app.idempotency_keys TO dsr_retention;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            DROP TABLE app.idempotency_keys;
            ALTER TABLE app.project_services DROP CONSTRAINT fk_project_services__created_by;
            DROP INDEX app.ix_project_services__created_by;
            ALTER TABLE app.project_services DROP COLUMN created_by, DROP COLUMN created_at;
            """);
    }
}
