using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B1 M3 t2: DBA review B1-1 (P3M1-1, client decision 2026-12-20): <c>app.consents</c> is append-only. The only allowed
/// change is clearing <c>ip</c> (account deletion, FR-10); DELETE and TRUNCATE are refused (DELETE only through the
/// retention gate, and no CONSENTS policy exists, so never today). Also B1-2: the view <c>v_freelancer_overview</c> is
/// SELECT-only for <c>dsr_app</c>.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261220030000_ConsentsAppendOnly")]
public sealed class ConsentsAppendOnly : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            REVOKE UPDATE, DELETE ON app.consents FROM dsr_app;
            GRANT UPDATE (ip) ON app.consents TO dsr_app;

            CREATE FUNCTION app.tg_consents_ip_clear_only() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.ip IS NULL AND (to_jsonb(NEW) - 'ip') = (to_jsonb(OLD) - 'ip') THEN
                    RETURN NEW;
                END IF;
                RAISE EXCEPTION 'app.consents is append-only: only clearing ip is allowed' USING ERRCODE = '42501';
            END $$;
            REVOKE EXECUTE ON FUNCTION app.tg_consents_ip_clear_only() FROM PUBLIC;
            GRANT EXECUTE ON FUNCTION app.tg_consents_ip_clear_only() TO dsr_app, dsr_retention;

            CREATE TRIGGER trg_consents_ip_clear_only BEFORE UPDATE ON app.consents
                FOR EACH ROW EXECUTE FUNCTION app.tg_consents_ip_clear_only();
            CREATE TRIGGER trg_consents_append_only BEFORE DELETE ON app.consents
                FOR EACH ROW EXECUTE FUNCTION app.tg_append_only('accepted_at', 'CONSENTS');
            CREATE TRIGGER trg_consents_no_truncate BEFORE TRUNCATE ON app.consents
                FOR EACH STATEMENT EXECUTE FUNCTION app.tg_append_only();

            REVOKE INSERT, UPDATE, DELETE ON app.v_freelancer_overview FROM dsr_app;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            GRANT INSERT, UPDATE, DELETE ON app.v_freelancer_overview TO dsr_app;
            DROP TRIGGER trg_consents_no_truncate ON app.consents;
            DROP TRIGGER trg_consents_append_only ON app.consents;
            DROP TRIGGER trg_consents_ip_clear_only ON app.consents;
            DROP FUNCTION app.tg_consents_ip_clear_only();
            REVOKE UPDATE (ip) ON app.consents FROM dsr_app;
            GRANT UPDATE, DELETE ON app.consents TO dsr_app;
            """);
    }
}
