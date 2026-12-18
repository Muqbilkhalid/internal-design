# Draft from session f3: ERD v1.1 §3 (cross-cutting) and §6, for merging into docs/database/erd.md

This was written by session designer-service-requests-f3 for task t2. While I was working, another session was editing
`docs/database/erd.md` (§0–§2 were already v1.1, §3/§5/§6 were still v0.9). I did not overwrite it. This draft holds
my version of the parts still missing, in line with the Tech Lead decisions: retention periods are configuration in
`retention_policies`, ratings are purged with their project, drafts are purged after 12 months, and the retention
exception uses the retention role + a session flag + a per-row/per-project age check.

## 3.1 Roles, ownership and grants (DBA-2, DBA-16)

Admin bootstrap, once per environment (not in EF migrations):
```sql
CREATE DATABASE platform ENCODING 'UTF8' LC_COLLATE 'en_US.UTF-8' LC_CTYPE 'en_US.UTF-8' TEMPLATE template0;  -- DBA-5
CREATE ROLE platform_owner NOLOGIN;
CREATE ROLE platform_migrator LOGIN IN ROLE platform_owner;
CREATE ROLE platform_app LOGIN;
CREATE ROLE platform_retention LOGIN;
CREATE ROLE platform_readonly LOGIN;
ALTER ROLE platform_migrator SET role = 'platform_owner';
CREATE SCHEMA app AUTHORIZATION platform_owner;
CREATE SCHEMA hangfire AUTHORIZATION platform_owner;
CREATE EXTENSION IF NOT EXISTS pg_trgm WITH SCHEMA app;
REVOKE ALL ON DATABASE platform FROM PUBLIC;
GRANT CONNECT ON DATABASE platform TO platform_app, platform_retention, platform_readonly, platform_migrator;
ALTER ROLE platform_app SET statement_timeout = '15s';
ALTER ROLE platform_app SET idle_in_transaction_session_timeout = '30s';
ALTER ROLE platform_app SET lock_timeout = '5s';
ALTER ROLE platform_app CONNECTION LIMIT 120;
ALTER ROLE platform_migrator SET lock_timeout = '5s';
ALTER ROLE platform_retention SET statement_timeout = '5min';
ALTER ROLE platform_readonly SET statement_timeout = '60s';
ALTER ROLE platform_readonly SET default_transaction_read_only = on;
ALTER ROLE platform_readonly CONNECTION LIMIT 5;
```
First migration (runs as platform_owner):
```sql
GRANT USAGE ON SCHEMA app TO platform_app, platform_retention, platform_readonly;
GRANT USAGE ON SCHEMA hangfire TO platform_app;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO platform_app;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app, hangfire GRANT USAGE, SELECT ON SEQUENCES TO platform_app;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA hangfire GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO platform_app;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app GRANT SELECT ON TABLES TO platform_readonly;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app GRANT EXECUTE ON FUNCTIONS TO platform_app, platform_retention, platform_readonly;
```
Table migration: revoke UPDATE/DELETE/TRUNCATE on the four append-only tables from platform_app; revoke writes on
retention_policies; give platform_retention SELECT, DELETE on the purge tree and technical tables, column UPDATE on
the personal columns of users/projects/consents and on files.storage_deleted_at, and INSERT on audit_log. Revoke
platform_readonly SELECT on users, external_logins, consents, security_events, token/OTP/device tables, chat_messages
and projects; give it masked views v_support_users (email `ab***@domain`, mobile `***1234`) and v_support_projects
(no address or map pin). Hangfire: PrepareSchemaIfNecessary = false at runtime; installed by the migrator step. CI
checks: no object in app/hangfire owned by anyone other than platform_owner; platform_app has only INSERT/SELECT on
the append-only tables.

## 3.2 Retention exception in the protection triggers (DBA-1, DBA-11)
```sql
CREATE OR REPLACE FUNCTION app.project_purge_eligible(p_project uuid) RETURNS boolean LANGUAGE sql STABLE AS $$
  SELECT EXISTS (SELECT 1 FROM app.projects p WHERE p.id = p_project AND (
     (p.status IN ('COMPLETED','CANCELLED') AND p.closed_at < now() - (SELECT min_age FROM app.retention_policies WHERE policy_key = 'PROJECT_CLOSED'))
  OR (p.status = 'DRAFT' AND p.updated_at < now() - (SELECT min_age FROM app.retention_policies WHERE policy_key = 'DRAFT_INACTIVE'))));
$$;

-- mode AGE: arg1 = 'time_column:POLICY_KEY'; PROJECT/SERVICE/CONVERSATION: arg1 = parent id column;
-- PROJECT_OR_AGE: arg1 = project_id column, arg2 = 'time_column:POLICY_KEY' used when project_id IS NULL
CREATE OR REPLACE FUNCTION app.retention_delete_allowed(p_mode text, p_row jsonb, p_arg1 text, p_arg2 text DEFAULT NULL)
RETURNS boolean LANGUAGE plpgsql STABLE AS $$
DECLARE v_project uuid; v_age interval; v_spec text := p_arg1;
BEGIN
  IF NOT pg_has_role(session_user, 'platform_retention', 'MEMBER')
     OR coalesce(current_setting('app.retention_purge', true), '') <> 'on' THEN RETURN false; END IF;
  IF p_mode = 'PROJECT_OR_AGE' THEN
     IF (p_row ->> p_arg1) IS NULL THEN p_mode := 'AGE'; v_spec := p_arg2; ELSE p_mode := 'PROJECT'; END IF;
  END IF;
  IF p_mode = 'AGE' THEN
     SELECT min_age INTO v_age FROM app.retention_policies WHERE policy_key = split_part(v_spec, ':', 2);
     RETURN v_age IS NOT NULL AND (p_row ->> split_part(v_spec, ':', 1))::timestamptz < now() - v_age;
  END IF;
  v_project := CASE p_mode
     WHEN 'PROJECT' THEN (p_row ->> p_arg1)::uuid
     WHEN 'SERVICE' THEN (SELECT project_id FROM app.project_services WHERE id = (p_row ->> p_arg1)::uuid)
     WHEN 'CONVERSATION' THEN (SELECT project_id FROM app.conversations WHERE id = (p_row ->> p_arg1)::uuid) END;
  RETURN v_project IS NOT NULL
     AND v_project::text = coalesce(current_setting('app.purge_project_id', true), '')
     AND app.project_purge_eligible(v_project);
END $$;

CREATE OR REPLACE FUNCTION app.tg_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' AND app.retention_delete_allowed(TG_ARGV[0], to_jsonb(OLD), TG_ARGV[1], TG_ARGV[2]) THEN
     RETURN OLD;
  END IF;
  RAISE EXCEPTION 'app.%: % is not allowed on an append-only table', TG_TABLE_NAME, TG_OP USING ERRCODE = '42501';
END $$;
```
Why per-project and not only per-row age: rows written after a project closes (a rating, a hidden-comment audit
row, a late chat message) can be younger than the policy age when the project itself is eligible. A pure row-age
check would block the project purge.

| Table | Trigger arguments |
|---|---|
| service_status_history | ('PROJECT','project_id') |
| assignment_history | ('PROJECT','project_id') |
| audit_log | ('PROJECT_OR_AGE','project_id','occurred_at:AUDIT_LOG') |
| security_events | ('AGE','occurred_at:SECURITY_EVENTS') |
| chat_messages (immutable trigger, DELETE branch) | ('CONVERSATION','conversation_id') |
| ratings (immutable trigger, DELETE branch) | ('PROJECT','project_id') |
| deliverables (frozen trigger, BEFORE INSERT OR UPDATE OR DELETE) | ('SERVICE','project_service_id') |

TRUNCATE always raises. The BR-01/BR-03 constraint triggers lock the users / freelancer_profiles row first.

## 3.3 Project purge procedure (order)
One project per transaction, as platform_retention, at most 200 per night:
0. Select candidates through ix_projects__closed / the draft index.
1. Outside the transaction: delete the storage objects and set files.storage_deleted_at (idempotent).
2. `BEGIN; SET LOCAL app.retention_purge='on'; SET LOCAL app.purge_project_id='<p>';` lock the project row and
   re-check eligibility.
3. Delete in this order: notifications → service_reminders → (draft_purge_notices) → ratings →
   chat_message_attachments → chat_read_markers → chat_messages → conversations → deliverables → delivery_rounds →
   info_request_attachments → service_info_requests → assignment_history → service_status_history →
   service_assignments → project_references → project_spaces → project_styles → audit_log (project rows) →
   project_services (implementation services first, then the rest) → files → projects.
   For this to work, `project_services.current_assignment_id` must use a composite FK with
   `ON DELETE NO ACTION DEFERRABLE INITIALLY DEFERRED` (not RESTRICT), so that it is checked at commit.
4. Insert audit_log PROJECT_PURGED / DRAFT_PURGED (project_id NULL, entity_id = p, new_values = {reference}).
5. COMMIT.

## 3.4 Outbox lease (DBA-4)
Poll + claim in one statement: CTE `SELECT … WHERE status IN ('PENDING','FAILED','PROCESSING') AND next_attempt_at <=
now() ORDER BY next_attempt_at LIMIT 50 FOR UPDATE SKIP LOCKED`, then `UPDATE status='PROCESSING', attempts+1,
next_attempt_at = now()+5 min RETURNING`. Use the same pattern for dispatches; the idempotency key goes to the provider.

## 3.5 Arabic search (DBA-5)
`app.normalize_search(t)` = `lower(regexp_replace(translate(t,'أإآٱىةـ','ااااية'),'[ً-ٰٟ]','','g'))`, IMMUTABLE. Generated
columns title_search and full_name_search, each with a GIN trigram index. Lookup name_ar is unique on the normalized
value. The search term is normalized by the same function. The database must be UTF-8 with a UTF-8 ctype; acceptance
test: `show_trgm('مجلس رجال')` is not `{}`.

## Other notes
- ck on service_status_history: `from_status IS DISTINCT FROM to_status OR transition_code = 'T-21'` (T-21
  reassign PENDING_ACCEPTANCE → PENDING_ACCEPTANCE is the only legal self-transition) (DBA-15).
- `ck_project_services__current_pair`: `(current_assignment_id IS NULL) = (current_freelancer_id IS NULL)`, so the
  3-column FK (MATCH SIMPLE) is never skipped (DBA-6).
- §6 still open: O-1 retention periods (client/PDPL), O-2 BR-05 (PM Q-5), O-3 cloud provider (Q-1), O-4 prove the
  generated-column FK, the deferrable FK and NULLS NOT DISTINCT in the first migration, O-5 integration tests for the
  purge, triggers and grants.
