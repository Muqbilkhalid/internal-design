using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// DBA review p6 M2 (2026-12-22-p6-m2.md): P6M2-1 ratings list index, P6M2-2 delivered-round freeze trigger,
/// P6M2-3 rating insert check, P6M2-4 narrower grants for <c>dsr_app</c>. The code never deletes rounds, ratings or
/// questions and only updates the comment-hide columns of a rating; <c>dsr_retention</c> keeps its DELETE (purge).
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261222030000_B3Guards")]
public sealed class B3Guards : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            CREATE INDEX ix_ratings__created ON app.ratings (created_at DESC, id DESC);

            CREATE FUNCTION app.tg_delivery_rounds_guard() RETURNS trigger LANGUAGE plpgsql AS $fn$
            BEGIN
              IF TG_OP = 'DELETE' THEN
                IF OLD.status = 'DRAFT' THEN RETURN OLD; END IF;
                IF app.retention_delete_allowed(COALESCE(OLD.delivered_at, now()), 'PROJECT_CLOSED') THEN RETURN OLD; END IF;
                RAISE EXCEPTION 'app.delivery_rounds: a delivered round can not be deleted' USING ERRCODE = '42501';
              END IF;
              IF OLD.status = 'DRAFT' THEN
                RETURN NEW;
              END IF;
              IF (NEW.id, NEW.project_service_id, NEW.round_no, NEW.freelancer_id, NEW.delivery_note, NEW.delivered_at, NEW.delivered_by)
                 IS DISTINCT FROM (OLD.id, OLD.project_service_id, OLD.round_no, OLD.freelancer_id, OLD.delivery_note, OLD.delivered_at, OLD.delivered_by)
                 OR NOT (OLD.status = 'DELIVERED' AND NEW.status IN ('ACCEPTED','REVISION_REQUESTED')) THEN
                RAISE EXCEPTION 'app.delivery_rounds: a delivered round is frozen (only DELIVERED -> ACCEPTED / REVISION_REQUESTED)' USING ERRCODE = '42501';
              END IF;
              RETURN NEW;
            END $fn$;
            CREATE TRIGGER trg_delivery_rounds_guard BEFORE UPDATE OR DELETE ON app.delivery_rounds
              FOR EACH ROW EXECUTE FUNCTION app.tg_delivery_rounds_guard();

            CREATE FUNCTION app.tg_ratings_insert_check() RETURNS trigger LANGUAGE plpgsql AS $fn$
            BEGIN
              IF NOT EXISTS (SELECT 1 FROM app.project_services s JOIN app.projects p ON p.id = s.project_id
                             WHERE s.id = NEW.project_service_id AND s.project_id = NEW.project_id AND s.status = 'COMPLETED'
                               AND s.current_freelancer_id = NEW.freelancer_id AND p.client_id = NEW.client_id) THEN
                RAISE EXCEPTION 'app.ratings: only the client can rate the freelancer of a completed service' USING ERRCODE = '23514';
              END IF;
              RETURN NEW;
            END $fn$;
            CREATE TRIGGER trg_ratings_insert_check BEFORE INSERT ON app.ratings
              FOR EACH ROW EXECUTE FUNCTION app.tg_ratings_insert_check();

            REVOKE DELETE ON app.ratings, app.delivery_rounds, app.service_info_requests FROM dsr_app;
            REVOKE UPDATE ON app.ratings FROM dsr_app;
            GRANT UPDATE (comment_hidden, comment_hidden_at, comment_hidden_by, comment_hidden_reason) ON app.ratings TO dsr_app;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            REVOKE UPDATE (comment_hidden, comment_hidden_at, comment_hidden_by, comment_hidden_reason) ON app.ratings FROM dsr_app;
            GRANT UPDATE ON app.ratings TO dsr_app;
            GRANT DELETE ON app.ratings, app.delivery_rounds, app.service_info_requests TO dsr_app;
            DROP TRIGGER trg_ratings_insert_check ON app.ratings;
            DROP FUNCTION app.tg_ratings_insert_check();
            DROP TRIGGER trg_delivery_rounds_guard ON app.delivery_rounds;
            DROP FUNCTION app.tg_delivery_rounds_guard();
            DROP INDEX app.ix_ratings__created;
            """);
    }
}
