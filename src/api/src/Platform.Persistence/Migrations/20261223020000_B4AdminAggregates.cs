using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B4 M3 t2 (DBA review 2026-12-22-p7-m3 §4): maintained aggregates so the admin dashboard and lists stay under 1 s at 40k services
/// (P7M3-1 <c>service_status_counts</c>, P7M3-2 <c>client_wait_services</c>, P7M3-3 <c>freelancer_workload</c> + view rewrite), two indexes for the
/// admin project list (P7M3-4), and grants / guard (P7M3-5 chat attachments immutable, P7M3-6 <c>dsr_app</c> cannot write the rating summary).
/// All three tables are filled by a backfill and kept by SECURITY DEFINER triggers; the application roles only read them.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261223020000_B4AdminAggregates")]
public sealed class B4AdminAggregates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            -- ===== P7M3-1: services per status =====
            CREATE TABLE app.service_status_counts (
                status text NOT NULL,
                services_count integer NOT NULL,
                CONSTRAINT pk_service_status_counts PRIMARY KEY (status),
                CONSTRAINT ck_service_status_counts__count CHECK (services_count >= 0)
            );
            INSERT INTO app.service_status_counts (status, services_count) SELECT status, count(*) FROM app.project_services GROUP BY status;

            CREATE FUNCTION app.tg_service_status_counts() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = app, pg_temp AS $fn$
            BEGIN
              IF TG_OP IN ('UPDATE', 'DELETE') THEN
                UPDATE app.service_status_counts SET services_count = greatest(services_count - 1, 0) WHERE status = OLD.status;
              END IF;
              IF TG_OP IN ('UPDATE', 'INSERT') THEN
                INSERT INTO app.service_status_counts (status, services_count) VALUES (NEW.status, 1)
                ON CONFLICT (status) DO UPDATE SET services_count = service_status_counts.services_count + 1;
              END IF;
              RETURN NULL;
            END $fn$;
            CREATE TRIGGER trg_service_status_counts_ins_del AFTER INSERT OR DELETE ON app.project_services
              FOR EACH ROW EXECUTE FUNCTION app.tg_service_status_counts();
            CREATE TRIGGER trg_service_status_counts_upd AFTER UPDATE OF status ON app.project_services
              FOR EACH ROW WHEN (OLD.status IS DISTINCT FROM NEW.status) EXECUTE FUNCTION app.tg_service_status_counts();

            -- ===== P7M3-2: services waiting for their client (no FK: the DELETE trigger removes the row, so the purge needs no extra right) =====
            CREATE TABLE app.client_wait_services (
                project_service_id uuid NOT NULL,
                client_id uuid NOT NULL,
                waiting_since timestamptz NOT NULL,
                CONSTRAINT pk_client_wait_services PRIMARY KEY (project_service_id)
            );
            CREATE INDEX ix_client_wait_services__since ON app.client_wait_services (waiting_since) INCLUDE (client_id);
            INSERT INTO app.client_wait_services (project_service_id, client_id, waiting_since)
              SELECT s.id, p.client_id, s.status_changed_at FROM app.project_services s JOIN app.projects p ON p.id = s.project_id
               WHERE s.status IN ('AWAITING_CLIENT', 'DELIVERED', 'PENDING_CLIENT_APPROVAL');

            CREATE FUNCTION app.tg_client_wait_services() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = app, pg_temp AS $fn$
            BEGIN
              IF TG_OP = 'DELETE' THEN
                DELETE FROM app.client_wait_services WHERE project_service_id = OLD.id;
                RETURN NULL;
              END IF;
              IF NEW.status IN ('AWAITING_CLIENT', 'DELIVERED', 'PENDING_CLIENT_APPROVAL') THEN
                INSERT INTO app.client_wait_services (project_service_id, client_id, waiting_since)
                  SELECT NEW.id, p.client_id, NEW.status_changed_at FROM app.projects p WHERE p.id = NEW.project_id
                ON CONFLICT (project_service_id) DO UPDATE SET client_id = EXCLUDED.client_id, waiting_since = EXCLUDED.waiting_since;
              ELSIF TG_OP = 'UPDATE' THEN
                DELETE FROM app.client_wait_services WHERE project_service_id = NEW.id;
              END IF;
              RETURN NULL;
            END $fn$;
            CREATE TRIGGER trg_client_wait_services_ins_upd AFTER INSERT OR UPDATE OF status, status_changed_at ON app.project_services
              FOR EACH ROW EXECUTE FUNCTION app.tg_client_wait_services();
            CREATE TRIGGER trg_client_wait_services_del AFTER DELETE ON app.project_services
              FOR EACH ROW EXECUTE FUNCTION app.tg_client_wait_services();

            -- ===== P7M3-3: open workload and pending offers per freelancer =====
            CREATE TABLE app.freelancer_workload (
                freelancer_id uuid NOT NULL,
                open_workload integer NOT NULL DEFAULT 0,
                pending_offers integer NOT NULL DEFAULT 0,
                CONSTRAINT pk_freelancer_workload PRIMARY KEY (freelancer_id),
                CONSTRAINT fk_freelancer_workload__user FOREIGN KEY (freelancer_id) REFERENCES app.users (id),
                CONSTRAINT ck_freelancer_workload__open CHECK (open_workload >= 0),
                CONSTRAINT ck_freelancer_workload__pending CHECK (pending_offers >= 0)
            );
            CREATE INDEX ix_freelancer_workload__open ON app.freelancer_workload (open_workload DESC, freelancer_id);
            INSERT INTO app.freelancer_workload (freelancer_id, open_workload, pending_offers)
              SELECT freelancer_id,
                     count(*) FILTER (WHERE state IN ('AWAITING_CLIENT_APPROVAL', 'ACTIVE')),
                     count(*) FILTER (WHERE state = 'OFFERED')
                FROM app.service_assignments
               WHERE state IN ('OFFERED', 'AWAITING_CLIENT_APPROVAL', 'ACTIVE') GROUP BY freelancer_id;

            CREATE FUNCTION app.fw_apply(p_freelancer uuid, p_open integer, p_pending integer) RETURNS void
              LANGUAGE sql SECURITY DEFINER SET search_path = app, pg_temp AS $fn$
              INSERT INTO app.freelancer_workload AS w (freelancer_id, open_workload, pending_offers)
              VALUES (p_freelancer, greatest(p_open, 0), greatest(p_pending, 0))
              ON CONFLICT (freelancer_id) DO UPDATE SET open_workload = greatest(w.open_workload + p_open, 0),
                                                        pending_offers = greatest(w.pending_offers + p_pending, 0);
              -- a freelancer with nothing open keeps no row (so a user can still be deleted)
              DELETE FROM app.freelancer_workload WHERE freelancer_id = p_freelancer AND open_workload = 0 AND pending_offers = 0;
            $fn$;

            CREATE FUNCTION app.tg_freelancer_workload() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = app, pg_temp AS $fn$
            DECLARE
              o_open int := 0; o_pend int := 0; n_open int := 0; n_pend int := 0;
            BEGIN
              IF TG_OP IN ('UPDATE', 'DELETE') THEN
                IF OLD.state IN ('AWAITING_CLIENT_APPROVAL', 'ACTIVE') THEN o_open := 1; ELSIF OLD.state = 'OFFERED' THEN o_pend := 1; END IF;
              END IF;
              IF TG_OP IN ('UPDATE', 'INSERT') THEN
                IF NEW.state IN ('AWAITING_CLIENT_APPROVAL', 'ACTIVE') THEN n_open := 1; ELSIF NEW.state = 'OFFERED' THEN n_pend := 1; END IF;
              END IF;
              IF TG_OP = 'UPDATE' AND OLD.freelancer_id = NEW.freelancer_id THEN
                IF n_open <> o_open OR n_pend <> o_pend THEN
                  PERFORM app.fw_apply(NEW.freelancer_id, n_open - o_open, n_pend - o_pend);
                END IF;
              ELSE
                IF o_open + o_pend > 0 THEN PERFORM app.fw_apply(OLD.freelancer_id, -o_open, -o_pend); END IF;
                IF n_open + n_pend > 0 THEN PERFORM app.fw_apply(NEW.freelancer_id, n_open, n_pend); END IF;
              END IF;
              RETURN NULL;
            END $fn$;
            CREATE TRIGGER trg_freelancer_workload_ins_del AFTER INSERT OR DELETE ON app.service_assignments
              FOR EACH ROW EXECUTE FUNCTION app.tg_freelancer_workload();
            CREATE TRIGGER trg_freelancer_workload_upd AFTER UPDATE OF state, freelancer_id ON app.service_assignments
              FOR EACH ROW EXECUTE FUNCTION app.tg_freelancer_workload();

            CREATE OR REPLACE VIEW app.v_freelancer_overview AS
            SELECT p.user_id AS freelancer_id,
                   COALESCE(w.open_workload, 0)::int AS open_workload,
                   COALESCE(w.pending_offers, 0)::int AS pending_offers,
                   r.avg_rating,
                   COALESCE(r.ratings_count, 0)::int AS ratings_count
            FROM app.freelancer_profiles p
            LEFT JOIN app.freelancer_workload w ON w.freelancer_id = p.user_id
            LEFT JOIN app.freelancer_rating_summary r ON r.freelancer_id = p.user_id;

            -- ===== P7M3-4: admin project list =====
            CREATE INDEX ix_project_services__type_status_project ON app.project_services (service_type, status, project_id) WHERE status <> 'DRAFT';
            CREATE INDEX ix_projects__updated_nodraft ON app.projects (updated_at DESC, id) WHERE status <> 'DRAFT';

            -- ===== P7M3-5 / -6: chat attachments are a record; the app cannot write the maintained tables =====
            CREATE FUNCTION app.tg_chat_message_attachments_guard() RETURNS trigger LANGUAGE plpgsql AS $fn$
            BEGIN
              IF TG_OP = 'DELETE' AND app.retention_delete_allowed(
                   (SELECT m.created_at FROM app.chat_messages m WHERE m.id = OLD.message_id), 'PROJECT_CLOSED') THEN
                RETURN OLD;
              END IF;
              RAISE EXCEPTION 'app.chat_message_attachments: % is not allowed', TG_OP USING ERRCODE = '42501';
            END $fn$;
            CREATE TRIGGER trg_chat_message_attachments_guard BEFORE UPDATE OR DELETE ON app.chat_message_attachments
              FOR EACH ROW EXECUTE FUNCTION app.tg_chat_message_attachments_guard();

            REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON app.service_status_counts, app.client_wait_services, app.freelancer_workload
              FROM dsr_app, dsr_retention;
            GRANT SELECT ON app.service_status_counts, app.client_wait_services, app.freelancer_workload TO dsr_app, dsr_retention;
            REVOKE EXECUTE ON FUNCTION app.fw_apply(uuid, integer, integer) FROM PUBLIC;
            REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON app.freelancer_rating_summary FROM dsr_app, dsr_retention;
            REVOKE DELETE ON app.chat_messages FROM dsr_app;
            REVOKE UPDATE, DELETE ON app.chat_message_attachments FROM dsr_app;

            ANALYZE app.service_status_counts;
            ANALYZE app.client_wait_services;
            ANALYZE app.freelancer_workload;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            GRANT UPDATE, DELETE ON app.chat_message_attachments TO dsr_app;
            GRANT DELETE ON app.chat_messages TO dsr_app;
            GRANT INSERT, UPDATE, DELETE ON app.freelancer_rating_summary TO dsr_app;
            DROP TRIGGER trg_chat_message_attachments_guard ON app.chat_message_attachments;
            DROP FUNCTION app.tg_chat_message_attachments_guard();
            DROP INDEX app.ix_projects__updated_nodraft;
            DROP INDEX app.ix_project_services__type_status_project;

            CREATE OR REPLACE VIEW app.v_freelancer_overview AS
            SELECT p.user_id AS freelancer_id,
                   COALESCE(a.open_workload, 0)::int AS open_workload,
                   COALESCE(a.pending_offers, 0)::int AS pending_offers,
                   r.avg_rating,
                   COALESCE(r.ratings_count, 0)::int AS ratings_count
            FROM app.freelancer_profiles p
            LEFT JOIN (
                SELECT freelancer_id,
                       count(*) FILTER (WHERE state IN ('AWAITING_CLIENT_APPROVAL', 'ACTIVE')) AS open_workload,
                       count(*) FILTER (WHERE state = 'OFFERED') AS pending_offers
                FROM app.service_assignments
                WHERE state IN ('OFFERED', 'AWAITING_CLIENT_APPROVAL', 'ACTIVE')
                GROUP BY freelancer_id) a ON a.freelancer_id = p.user_id
            LEFT JOIN app.freelancer_rating_summary r ON r.freelancer_id = p.user_id;

            DROP TRIGGER trg_freelancer_workload_upd ON app.service_assignments;
            DROP TRIGGER trg_freelancer_workload_ins_del ON app.service_assignments;
            DROP FUNCTION app.tg_freelancer_workload();
            DROP FUNCTION app.fw_apply(uuid, integer, integer);
            DROP TABLE app.freelancer_workload;

            DROP TRIGGER trg_client_wait_services_del ON app.project_services;
            DROP TRIGGER trg_client_wait_services_ins_upd ON app.project_services;
            DROP FUNCTION app.tg_client_wait_services();
            DROP TABLE app.client_wait_services;

            DROP TRIGGER trg_service_status_counts_upd ON app.project_services;
            DROP TRIGGER trg_service_status_counts_ins_del ON app.project_services;
            DROP FUNCTION app.tg_service_status_counts();
            DROP TABLE app.service_status_counts;
            """);
    }
}
