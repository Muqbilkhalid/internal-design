-- go-live-cleanup.sql: removes ALL QA / test data from a database, in one transaction.
-- Owner: DBA. Run through scripts/go-live-cleanup.ps1 (it passes the variables below).
-- psql variables:  -v dry_run=1   count only, ROLLBACK at the end (default 1: safe unless you say 0)
--                  -v keys_file=<path>  write the storage keys of the deleted files here (one per line)
--                  -v reset_counters=1  restart the project reference counter when no project is left (default 1)
-- Run ONLY before real users exist (production go-live) or on a copy. It never touches the lookups that real
-- data uses (cities, styles, ...), the 16 catalog services, the admin account(s) or the retention policies.
--
-- What is "QA data" (state of the choice, see docs/operations/production-readiness/05-go-live-cleanup.md):
--   users    e-mail starting qa- / perf-, the accounts m3-verify-client@ and m5-verify-client@, full name starting
--            "QA " / "qa-" / "perf-" (mobile-only test users have no e-mail), and every anonymized (deleted) account
--   projects every project of those clients, or whose title starts with qa / perf
--   catalog  services named "QA ..." (English) or starting with the Arabic word for "test"; lookup rows with code QA_*
-- Everything owned by them goes: services, history, assignments, rounds, deliverables, chat, notifications, outbox,
-- devices, tokens, ratings, consents, identity rows, audit / security rows about them, files rows (keys are listed).
-- The append-only / immutable guard triggers are disabled inside the transaction for the delete and enabled again
-- before the COMMIT (a rollback restores them too). Run it with the API and Worker stopped.

\set ON_ERROR_STOP on
\if :{?dry_run}
\else
\set dry_run 1
\endif
\if :{?reset_counters}
\else
\set reset_counters 1
\endif
\pset footer off
\pset null '-'

BEGIN;
SET LOCAL ROLE dsr_owner;
SET LOCAL lock_timeout = '30s';
SET LOCAL statement_timeout = 0;

CREATE TEMP TABLE report (seq serial, step text, n bigint) ON COMMIT DROP;

-- ---------------------------------------------------------------- 0. the QA sets
CREATE TEMP TABLE qa_users ON COMMIT DROP AS
SELECT u.id FROM app.users u
WHERE lower(coalesce(u.email, '')) ~ '^(qa-|perf-|m[35]-verify-client@)'
   OR lower(coalesce(u.user_name, '')) ~ '^(qa-|perf-)'
   OR lower(coalesce(u.full_name, '')) ~ '^(qa|perf)[ _-]'
   OR u.anonymized_at IS NOT NULL;

CREATE TEMP TABLE qa_projects ON COMMIT DROP AS
SELECT p.id FROM app.projects p
WHERE p.client_id IN (SELECT id FROM qa_users) OR lower(p.title) ~ '^(qa|perf)[ _-]';

CREATE TEMP TABLE qa_services ON COMMIT DROP AS
SELECT s.id FROM app.project_services s WHERE s.project_id IN (SELECT id FROM qa_projects);

CREATE TEMP TABLE qa_catalog ON COMMIT DROP AS
SELECT c.id FROM app.catalog_services c
WHERE lower(c.name_en) ~ '^qa[ _-]' OR c.name_ar LIKE U&'\0627\062E\062A\0628\0627\0631%';

CREATE TEMP TABLE qa_lookups (tbl text, id uuid) ON COMMIT DROP;
INSERT INTO qa_lookups SELECT 'cities', id FROM app.cities WHERE code ~ '^QA_';
INSERT INTO qa_lookups SELECT 'design_styles', id FROM app.design_styles WHERE code ~ '^QA_';
INSERT INTO qa_lookups SELECT 'property_types', id FROM app.property_types WHERE code ~ '^QA_';
INSERT INTO qa_lookups SELECT 'space_types', id FROM app.space_types WHERE code ~ '^QA_';

CREATE TEMP TABLE qa_files ON COMMIT DROP AS
SELECT f.id, f.storage_key, f.storage_deleted_at FROM app.files f
WHERE f.project_id IN (SELECT id FROM qa_projects) OR f.uploaded_by IN (SELECT id FROM qa_users);

CREATE TEMP TABLE qa_assignments ON COMMIT DROP AS
SELECT a.id FROM app.service_assignments a WHERE a.project_service_id IN (SELECT id FROM qa_services);

CREATE TEMP TABLE qa_rounds ON COMMIT DROP AS
SELECT r.id FROM app.delivery_rounds r WHERE r.project_service_id IN (SELECT id FROM qa_services);

-- ids used to find audit and outbox rows (entity_id is a uuid)
CREATE TEMP TABLE qa_ids ON COMMIT DROP AS
SELECT id FROM qa_users UNION SELECT id FROM qa_projects UNION SELECT id FROM qa_services
UNION SELECT id FROM qa_catalog UNION SELECT id FROM qa_lookups UNION SELECT id FROM qa_assignments
UNION SELECT id FROM qa_rounds UNION SELECT id FROM qa_files;
CREATE UNIQUE INDEX ON qa_ids (id);
CREATE TEMP TABLE qa_idtext ON COMMIT DROP AS SELECT id::text AS t FROM qa_ids;
CREATE UNIQUE INDEX ON qa_idtext (t);

INSERT INTO report(step, n) VALUES
 ('SET qa_users', (SELECT count(*) FROM qa_users)), ('SET qa_projects', (SELECT count(*) FROM qa_projects)),
 ('SET qa_services', (SELECT count(*) FROM qa_services)), ('SET qa_catalog_services', (SELECT count(*) FROM qa_catalog)),
 ('SET qa_lookup_rows', (SELECT count(*) FROM qa_lookups)), ('SET qa_files', (SELECT count(*) FROM qa_files));

-- ---------------------------------------------------------------- 1. pre-flight: mixed data stops the run
DO $$
DECLARE n bigint; bad text := '';
BEGIN
  SELECT count(*) INTO n FROM app.project_services s WHERE s.project_id NOT IN (SELECT id FROM qa_projects)
    AND (s.created_by IN (SELECT id FROM qa_users) OR s.current_freelancer_id IN (SELECT id FROM qa_users)
      OR s.catalog_service_id IN (SELECT id FROM qa_catalog));
  IF n > 0 THEN bad := bad || format(' services_of_real_projects_using_qa=%s', n); END IF;
  SELECT count(*) INTO n FROM app.service_assignments a WHERE a.project_service_id NOT IN (SELECT id FROM qa_services)
    AND (a.freelancer_id IN (SELECT id FROM qa_users) OR a.offered_by IN (SELECT id FROM qa_users));
  IF n > 0 THEN bad := bad || format(' assignments=%s', n); END IF;
  SELECT count(*) INTO n FROM app.chat_messages m JOIN app.conversations c ON c.id = m.conversation_id
    WHERE c.project_id NOT IN (SELECT id FROM qa_projects) AND m.sender_user_id IN (SELECT id FROM qa_users);
  IF n > 0 THEN bad := bad || format(' chat_messages=%s', n); END IF;
  SELECT count(*) INTO n FROM app.ratings r WHERE r.project_id NOT IN (SELECT id FROM qa_projects)
    AND (r.client_id IN (SELECT id FROM qa_users) OR r.freelancer_id IN (SELECT id FROM qa_users));
  IF n > 0 THEN bad := bad || format(' ratings=%s', n); END IF;
  SELECT count(*) INTO n FROM app.projects p WHERE p.id NOT IN (SELECT id FROM qa_projects)
    AND p.client_id IN (SELECT id FROM qa_users);
  IF n > 0 THEN bad := bad || format(' projects=%s', n); END IF;
  SELECT count(*) INTO n FROM qa_users q JOIN app.role_grants g ON g.user_id = q.id AND g.role = 'ADMIN' AND g.revoked_at IS NULL
    JOIN app.users u ON u.id = q.id WHERE u.anonymized_at IS NOT NULL AND lower(coalesce(u.full_name,'')) !~ '^(qa|perf)[ _-]';
  -- (an anonymized account that still holds an active ADMIN grant is never QA data: stop and look)
  IF n > 0 THEN bad := bad || format(' anonymized_admins=%s', n); END IF;
  IF bad <> '' THEN RAISE EXCEPTION 'go-live-cleanup stopped, QA and real data are mixed:%', bad; END IF;
END $$;

-- ---------------------------------------------------------------- 2. disable the guard triggers (restored at step 7)
CREATE TEMP TABLE dis_trg ON COMMIT DROP AS
SELECT t.tgrelid::regclass AS rel, t.tgname AS trg
FROM pg_trigger t JOIN pg_proc p ON p.oid = t.tgfoid
WHERE p.pronamespace = 'app'::regnamespace AND NOT t.tgisinternal AND t.tgenabled = 'O'
  AND p.proname IN ('tg_append_only', 'tg_consents_never_delete', 'tg_consents_ip_clear_only', 'tg_chat_messages_immutable',
                    'tg_chat_message_attachments_guard', 'tg_deliverables_frozen', 'tg_delivery_rounds_guard',
                    'tg_ratings_immutable', 'tg_info_requests_guard', 'tg_freelancer_work_roles_min_one');
DO $$ DECLARE r record; BEGIN
  FOR r IN SELECT * FROM dis_trg LOOP EXECUTE format('ALTER TABLE %s DISABLE TRIGGER %I', r.rel, r.trg); END LOOP;
END $$;

-- ---------------------------------------------------------------- 3. outbox / notifications (before the ids vanish)
CREATE TEMP TABLE qa_outbox ON COMMIT DROP AS
SELECT o.id FROM app.outbox_messages o
WHERE o.aggregate_id::text IN (SELECT t FROM qa_idtext)
   OR o.payload ->> 'projectId' IN (SELECT t FROM qa_idtext)
   OR o.payload ->> 'serviceId' IN (SELECT t FROM qa_idtext)
   OR o.payload ->> 'actorUserId' IN (SELECT t FROM qa_idtext)
   OR EXISTS (SELECT 1 FROM app.notification_dispatches d WHERE d.outbox_message_id = o.id
              AND d.recipient_user_id IN (SELECT id FROM qa_users));

WITH d AS (DELETE FROM app.notification_dispatches WHERE outbox_message_id IN (SELECT id FROM qa_outbox)
           OR recipient_user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'notification_dispatches', count(*) FROM d;
WITH d AS (DELETE FROM app.outbox_messages WHERE id IN (SELECT id FROM qa_outbox) RETURNING 1)
INSERT INTO report(step, n) SELECT 'outbox_messages', count(*) FROM d;
WITH d AS (DELETE FROM app.notifications WHERE user_id IN (SELECT id FROM qa_users)
           OR project_id IN (SELECT id FROM qa_projects) OR project_service_id IN (SELECT id FROM qa_services) RETURNING 1)
INSERT INTO report(step, n) SELECT 'notifications', count(*) FROM d;

-- ---------------------------------------------------------------- 4. project tree, children first
WITH d AS (DELETE FROM app.chat_message_attachments WHERE message_id IN
             (SELECT m.id FROM app.chat_messages m JOIN app.conversations c ON c.id = m.conversation_id
              WHERE c.project_id IN (SELECT id FROM qa_projects)) RETURNING 1)
INSERT INTO report(step, n) SELECT 'chat_message_attachments', count(*) FROM d;
WITH d AS (DELETE FROM app.chat_messages WHERE conversation_id IN
             (SELECT id FROM app.conversations WHERE project_id IN (SELECT id FROM qa_projects)) RETURNING 1)
INSERT INTO report(step, n) SELECT 'chat_messages', count(*) FROM d;
WITH d AS (DELETE FROM app.chat_read_markers WHERE user_id IN (SELECT id FROM qa_users)
           OR conversation_id IN (SELECT id FROM app.conversations WHERE project_id IN (SELECT id FROM qa_projects)) RETURNING 1)
INSERT INTO report(step, n) SELECT 'chat_read_markers', count(*) FROM d;
WITH d AS (DELETE FROM app.conversations WHERE project_id IN (SELECT id FROM qa_projects) RETURNING 1)
INSERT INTO report(step, n) SELECT 'conversations', count(*) FROM d;

WITH d AS (DELETE FROM app.ratings WHERE project_id IN (SELECT id FROM qa_projects) RETURNING 1)
INSERT INTO report(step, n) SELECT 'ratings', count(*) FROM d;
WITH d AS (DELETE FROM app.deliverables WHERE project_service_id IN (SELECT id FROM qa_services) RETURNING 1)
INSERT INTO report(step, n) SELECT 'deliverables', count(*) FROM d;
WITH d AS (DELETE FROM app.delivery_rounds WHERE project_service_id IN (SELECT id FROM qa_services) RETURNING 1)
INSERT INTO report(step, n) SELECT 'delivery_rounds', count(*) FROM d;
WITH d AS (DELETE FROM app.info_request_attachments WHERE info_request_id IN
             (SELECT id FROM app.service_info_requests WHERE project_service_id IN (SELECT id FROM qa_services)) RETURNING 1)
INSERT INTO report(step, n) SELECT 'info_request_attachments', count(*) FROM d;
WITH d AS (DELETE FROM app.service_info_requests WHERE project_service_id IN (SELECT id FROM qa_services) RETURNING 1)
INSERT INTO report(step, n) SELECT 'service_info_requests', count(*) FROM d;
WITH d AS (DELETE FROM app.assignment_history WHERE project_service_id IN (SELECT id FROM qa_services)
           OR actor_user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'assignment_history', count(*) FROM d;
WITH d AS (DELETE FROM app.service_status_history WHERE project_service_id IN (SELECT id FROM qa_services)
           OR triggered_by_service_id IN (SELECT id FROM qa_services) RETURNING 1)
INSERT INTO report(step, n) SELECT 'service_status_history', count(*) FROM d;
WITH d AS (DELETE FROM app.project_references WHERE project_id IN (SELECT id FROM qa_projects) RETURNING 1)
INSERT INTO report(step, n) SELECT 'project_references', count(*) FROM d;
WITH d AS (DELETE FROM app.service_reminders WHERE project_service_id IN (SELECT id FROM qa_services) RETURNING 1)
INSERT INTO report(step, n) SELECT 'service_reminders', count(*) FROM d;

-- break the services <-> assignments and the design -> implementation links (checks need a status that allows NULL)
WITH d AS (UPDATE app.project_services SET status = 'CANCELLED', completed_at = NULL, cancelled_at = coalesce(cancelled_at, now()), current_assignment_id = NULL, current_freelancer_id = NULL,
             linked_design_service_id = NULL
           WHERE id IN (SELECT id FROM qa_services) RETURNING 1)
INSERT INTO report(step, n) SELECT '(unlink services before delete)', count(*) FROM d;
WITH d AS (DELETE FROM app.service_assignments WHERE project_service_id IN (SELECT id FROM qa_services) RETURNING 1)
INSERT INTO report(step, n) SELECT 'service_assignments', count(*) FROM d;
WITH d AS (DELETE FROM app.project_services WHERE id IN (SELECT id FROM qa_services) RETURNING 1)
INSERT INTO report(step, n) SELECT 'project_services', count(*) FROM d;

-- audit rows about QA data (actor, project or entity); rows of the real admin about real data stay
WITH d AS (DELETE FROM app.audit_log WHERE actor_user_id IN (SELECT id FROM qa_users)
           OR project_id IN (SELECT id FROM qa_projects) OR entity_id IN (SELECT id FROM qa_ids) RETURNING 1)
INSERT INTO report(step, n) SELECT 'audit_log', count(*) FROM d;
WITH d AS (DELETE FROM app.projects WHERE id IN (SELECT id FROM qa_projects) RETURNING 1)
INSERT INTO report(step, n) SELECT 'projects (+spaces, styles, purge notices)', count(*) FROM d;

-- ---------------------------------------------------------------- 5. files rows (the objects are deleted by the wrapper's list)
WITH d AS (DELETE FROM app.files WHERE id IN (SELECT id FROM qa_files) RETURNING 1)
INSERT INTO report(step, n) SELECT 'files', count(*) FROM d;

-- ---------------------------------------------------------------- 6. users and everything that hangs on them
UPDATE app.users SET status_changed_by = NULL WHERE status_changed_by IN (SELECT id FROM qa_users);
WITH d AS (DELETE FROM app.freelancer_services WHERE freelancer_id IN (SELECT id FROM qa_users)
           OR catalog_service_id IN (SELECT id FROM qa_catalog) RETURNING 1)
INSERT INTO report(step, n) SELECT 'freelancer_services', count(*) FROM d;
WITH d AS (DELETE FROM app.freelancer_cities WHERE freelancer_id IN (SELECT id FROM qa_users)
           OR city_id IN (SELECT id FROM qa_lookups WHERE tbl = 'cities') RETURNING 1)
INSERT INTO report(step, n) SELECT 'freelancer_cities', count(*) FROM d;
WITH d AS (DELETE FROM app.freelancer_work_roles WHERE freelancer_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'freelancer_work_roles', count(*) FROM d;
WITH d AS (DELETE FROM app.freelancer_profiles WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'freelancer_profiles', count(*) FROM d;
WITH d AS (DELETE FROM app.freelancer_workload WHERE freelancer_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'freelancer_workload', count(*) FROM d;
WITH d AS (DELETE FROM app.freelancer_rating_summary WHERE freelancer_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'freelancer_rating_summary', count(*) FROM d;
WITH d AS (DELETE FROM app.consents WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'consents', count(*) FROM d;
WITH d AS (DELETE FROM app.external_logins WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'external_logins', count(*) FROM d;
WITH d AS (DELETE FROM app.refresh_tokens WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'refresh_tokens', count(*) FROM d;
WITH d AS (DELETE FROM app.user_devices WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'user_devices', count(*) FROM d;
WITH d AS (DELETE FROM app.user_tokens WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'user_tokens', count(*) FROM d;
WITH d AS (DELETE FROM app.user_claims WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'user_claims', count(*) FROM d;
WITH d AS (DELETE FROM app.user_action_tokens WHERE user_id IN (SELECT id FROM qa_users) OR created_by IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'user_action_tokens', count(*) FROM d;
WITH d AS (DELETE FROM app.notification_preferences WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'notification_preferences', count(*) FROM d;
WITH d AS (DELETE FROM app.idempotency_keys WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'idempotency_keys', count(*) FROM d;
-- OTP requests are short-lived and also exist for sign-ups that never became a user: all of them go
WITH d AS (DELETE FROM app.otp_requests WHERE user_id IN (SELECT id FROM qa_users) OR user_id IS NULL RETURNING 1)
INSERT INTO report(step, n) SELECT 'otp_requests', count(*) FROM d;
-- security events: those of QA users, and the anonymous ones (failed sign-ins, only hashes + IP) from the test period
WITH d AS (DELETE FROM app.security_events WHERE user_id IN (SELECT id FROM qa_users) OR user_id IS NULL RETURNING 1)
INSERT INTO report(step, n) SELECT 'security_events', count(*) FROM d;
WITH d AS (DELETE FROM app.memberships WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'memberships', count(*) FROM d;
WITH d AS (DELETE FROM app.role_grants WHERE user_id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'role_grants', count(*) FROM d;
WITH d AS (DELETE FROM app.audit_log WHERE actor_user_id IN (SELECT id FROM qa_users) OR entity_id IN (SELECT id FROM qa_ids) RETURNING 1)
INSERT INTO report(step, n) SELECT 'audit_log (2nd pass)', count(*) FROM d;
WITH d AS (DELETE FROM app.users WHERE id IN (SELECT id FROM qa_users) RETURNING 1)
INSERT INTO report(step, n) SELECT 'users', count(*) FROM d;

-- QA catalog services and lookup rows (only now that nothing points at them)
WITH d AS (DELETE FROM app.catalog_services WHERE id IN (SELECT id FROM qa_catalog) RETURNING 1)
INSERT INTO report(step, n) SELECT 'catalog_services', count(*) FROM d;
WITH d AS (DELETE FROM app.cities WHERE id IN (SELECT id FROM qa_lookups WHERE tbl = 'cities') RETURNING 1)
INSERT INTO report(step, n) SELECT 'cities (QA_*)', count(*) FROM d;
WITH d AS (DELETE FROM app.design_styles WHERE id IN (SELECT id FROM qa_lookups WHERE tbl = 'design_styles') RETURNING 1)
INSERT INTO report(step, n) SELECT 'design_styles (QA_*)', count(*) FROM d;
WITH d AS (DELETE FROM app.property_types WHERE id IN (SELECT id FROM qa_lookups WHERE tbl = 'property_types') RETURNING 1)
INSERT INTO report(step, n) SELECT 'property_types (QA_*)', count(*) FROM d;
WITH d AS (DELETE FROM app.space_types WHERE id IN (SELECT id FROM qa_lookups WHERE tbl = 'space_types') RETURNING 1)
INSERT INTO report(step, n) SELECT 'space_types (QA_*)', count(*) FROM d;

-- the next real project starts at PRJ-<year>-000001 when no project is left
WITH d AS (UPDATE app.reference_counters SET last_value = 0
           WHERE :reset_counters = 1 AND NOT EXISTS (SELECT 1 FROM app.projects) AND last_value <> 0 RETURNING 1)
INSERT INTO report(step, n) SELECT 'reference_counters reset', count(*) FROM d;

-- ---------------------------------------------------------------- 7. guards back on, then prove nothing is left
DO $$ DECLARE r record; BEGIN
  FOR r IN SELECT * FROM dis_trg LOOP EXECUTE format('ALTER TABLE %s ENABLE TRIGGER %I', r.rel, r.trg); END LOOP;
END $$;

DO $$
DECLARE bad text := ''; n bigint;
BEGIN
  SELECT count(*) INTO n FROM app.users u WHERE lower(coalesce(u.email,'')) ~ '^(qa-|perf-|m[35]-verify-client@)'
    OR lower(coalesce(u.full_name,'')) ~ '^(qa|perf)[ _-]' OR u.anonymized_at IS NOT NULL;
  IF n > 0 THEN bad := bad || format(' users=%s', n); END IF;
  SELECT count(*) INTO n FROM app.projects p WHERE lower(p.title) ~ '^(qa|perf)[ _-]' OR p.client_id IN (SELECT id FROM qa_users);
  IF n > 0 THEN bad := bad || format(' projects=%s', n); END IF;
  SELECT count(*) INTO n FROM app.catalog_services c WHERE lower(c.name_en) ~ '^qa[ _-]';
  IF n > 0 THEN bad := bad || format(' catalog=%s', n); END IF;
  SELECT count(*) INTO n FROM app.files f WHERE f.id IN (SELECT id FROM qa_files) OR f.uploaded_by IN (SELECT id FROM qa_users);
  IF n > 0 THEN bad := bad || format(' files=%s', n); END IF;
  SELECT count(*) INTO n FROM app.audit_log a WHERE a.actor_user_id IN (SELECT id FROM qa_users) OR a.entity_id IN (SELECT id FROM qa_ids);
  IF n > 0 THEN bad := bad || format(' audit=%s', n); END IF;
  SELECT count(*) INTO n FROM app.outbox_messages o WHERE o.payload ->> 'projectId' IN (SELECT t FROM qa_idtext);
  IF n > 0 THEN bad := bad || format(' outbox=%s', n); END IF;
  SELECT count(*) INTO n FROM app.cities WHERE code ~ '^QA_';
  IF n > 0 THEN bad := bad || format(' lookups=%s', n); END IF;
  IF bad <> '' THEN RAISE EXCEPTION 'go-live-cleanup: QA rows remain:%', bad; END IF;
END $$;

-- ---------------------------------------------------------------- 8. report
\echo '== rows deleted per step (SET lines = what was selected) =='
SELECT step, n FROM report ORDER BY seq;
\echo '== rows kept (real data) =='
SELECT 'users' AS tbl, count(*) AS n FROM app.users UNION ALL SELECT 'role_grants', count(*) FROM app.role_grants
UNION ALL SELECT 'projects', count(*) FROM app.projects UNION ALL SELECT 'project_services', count(*) FROM app.project_services
UNION ALL SELECT 'catalog_services', count(*) FROM app.catalog_services UNION ALL SELECT 'cities', count(*) FROM app.cities
UNION ALL SELECT 'design_styles', count(*) FROM app.design_styles UNION ALL SELECT 'property_types', count(*) FROM app.property_types
UNION ALL SELECT 'space_types', count(*) FROM app.space_types UNION ALL SELECT 'retention_policies', count(*) FROM app.retention_policies
UNION ALL SELECT 'audit_log', count(*) FROM app.audit_log UNION ALL SELECT 'files', count(*) FROM app.files
UNION ALL SELECT 'outbox_messages', count(*) FROM app.outbox_messages UNION ALL SELECT 'security_events', count(*) FROM app.security_events
UNION ALL SELECT 'consents', count(*) FROM app.consents;
\echo '== kept user accounts (must be only the real admin(s)) =='
SELECT u.email, u.full_name, (SELECT string_agg(g.role, ',') FROM app.role_grants g WHERE g.user_id = u.id AND g.revoked_at IS NULL) AS roles FROM app.users u ORDER BY u.created_at;

\if :{?keys_file}
\o :keys_file
\pset tuples_only on
SELECT storage_key FROM qa_files WHERE storage_deleted_at IS NULL ORDER BY storage_key;
\pset tuples_only off
\o
\endif

\if :dry_run
\echo '== DRY RUN: rolling back, nothing changed =='
ROLLBACK;
\else
\echo '== COMMIT =='
COMMIT;
\endif
