<!-- Part 8 of 10 of erd.md (database/erd.md). Contents: ../erd.md. §3.6–§3.9 are in part 10 -->
## 3. Cross-cutting design (v1.1)

### 3.1 Append-only and immutability (AUD-04, NFR-21, architecture §10.1)

**Database roles**

| Role | Login | Used by | Rights |
|---|---|---|---|
| `platform_owner` | no | Owns schemas `app` and `hangfire` and **every** object in them | All |
| `platform_migrator` | yes | CI/CD migration step (`dotnet ef database update` / bundle) and the Hangfire schema install | Member of `platform_owner`, with `SET role = platform_owner` so everything it creates is owned by `platform_owner` (DBA-2) |
| `platform_app` | yes | API and Worker (incl. Hangfire) | DML on normal tables; **INSERT, SELECT only** on append-only tables; DML on `hangfire` tables; sequences |
| `platform_retention` | yes | Retention / anonymization / purge jobs (separate connection string, §3.6) | `SELECT, DELETE` on purgeable tables; `UPDATE` on personal columns and `project_services.current_assignment_id`; `INSERT` on `audit_log` (PROJECT_PURGED); nothing else |
| `platform_readonly` | yes | Support / reporting | `SELECT` on non-personal tables; contact data only through masked views (DBA-16); read-only sessions |

**(a) Bootstrap, once per environment, by the provider's admin user (IaC / runbook, not an EF migration).**
Passwords come from the secret manager.

```sql
CREATE DATABASE platform ENCODING 'UTF8' LC_COLLATE 'en_US.UTF-8' LC_CTYPE 'en_US.UTF-8' TEMPLATE template0;
-- (or LOCALE_PROVIDER builtin BUILTIN_LOCALE 'C.UTF-8' on PG 17); acceptance: SELECT show_trgm('مجلس رجال') <> '{}'

CREATE ROLE platform_owner     NOLOGIN;
CREATE ROLE platform_migrator  LOGIN IN ROLE platform_owner;
CREATE ROLE platform_app       LOGIN;
CREATE ROLE platform_retention LOGIN;
CREATE ROLE platform_readonly  LOGIN;
ALTER ROLE platform_migrator SET role = 'platform_owner';      -- objects it creates are owned by platform_owner

\connect platform
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE SCHEMA app      AUTHORIZATION platform_owner;
CREATE SCHEMA hangfire AUTHORIZATION platform_owner;
REVOKE ALL ON DATABASE platform FROM PUBLIC;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
GRANT CONNECT ON DATABASE platform TO platform_app, platform_retention, platform_readonly, platform_migrator;

-- per-role limits (DBA-16)
ALTER ROLE platform_app       SET statement_timeout = '15s';
ALTER ROLE platform_app       SET idle_in_transaction_session_timeout = '30s';
ALTER ROLE platform_app       SET lock_timeout = '5s';
ALTER ROLE platform_migrator  SET lock_timeout = '5s';          -- a migration fails and retries instead of blocking traffic
ALTER ROLE platform_retention SET statement_timeout = '5min';
ALTER ROLE platform_readonly  SET statement_timeout = '60s';
ALTER ROLE platform_readonly  SET default_transaction_read_only = on;
ALTER ROLE platform_app       CONNECTION LIMIT 120;             -- API 4 × 30 pool; Worker/Hangfire share it (dba-review §6)
ALTER ROLE platform_readonly  CONNECTION LIMIT 5;
```

**(b) First EF migration (runs as `platform_owner` through `platform_migrator`), `migrationBuilder.Sql`.**

```sql
GRANT USAGE ON SCHEMA app      TO platform_app, platform_retention, platform_readonly;
GRANT USAGE ON SCHEMA hangfire TO platform_app;

ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO platform_app;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app
    GRANT SELECT ON TABLES TO platform_readonly;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app, hangfire
    GRANT USAGE, SELECT ON SEQUENCES TO platform_app;           -- user_claims.id, identity columns (seq)
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA hangfire
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO platform_app;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app
    GRANT EXECUTE ON FUNCTIONS TO platform_app, platform_retention, platform_readonly;
```

**(c) Per-table grants (in the migration that creates the table; checklist item in migration review, DBA-2).**

```sql
-- append-only tables: remove what the default privileges gave
REVOKE UPDATE, DELETE, TRUNCATE ON
    app.service_status_history, app.assignment_history, app.audit_log, app.security_events
    FROM platform_app;
REVOKE INSERT, UPDATE, DELETE ON app.retention_policies FROM platform_app;   -- read-only config

-- platform_readonly: no secrets, no raw contact data (DBA-16)
REVOKE SELECT ON app.refresh_tokens, app.otp_requests, app.user_action_tokens, app.user_devices,
                 app.users, app.external_logins, app.consents, app.security_events,
                 app.projects, app.chat_messages
    FROM platform_readonly;
CREATE VIEW app.v_support_users AS            -- owner = platform_owner; security_invoker = false (default)
    SELECT u.id, u.full_name, u.status, u.preferred_language, u.email_confirmed, u.mobile_confirmed,
           regexp_replace(u.email, '^(.).*(@.*)$', '\1***\2')             AS email_masked,
           CASE WHEN u.mobile_e164 IS NOT NULL THEN '***' || right(u.mobile_e164, 3) END AS mobile_masked,
           u.created_at, u.last_sign_in_at, u.anonymized_at
    FROM app.users u;
CREATE VIEW app.v_support_projects AS         -- no district, address_text, location_lat/lng
    SELECT id, reference, client_id, title, status, property_type_id, city_id, total_area_m2,
           budget_from_sar, budget_to_sar, expected_completion_date, submitted_at, work_started_at,
           closed_at, created_at, updated_at
    FROM app.projects;
GRANT SELECT ON app.v_support_users, app.v_support_projects TO platform_readonly;
-- chat bodies, security events and unmasked contact data: only through the API admin screens (logged)

-- platform_retention (§3.6)
GRANT SELECT ON ALL TABLES IN SCHEMA app TO platform_retention;     -- repeated per new table
GRANT DELETE ON
    app.projects, app.project_spaces, app.project_styles, app.project_references, app.project_services,
    app.draft_purge_notices, app.service_reminders, app.service_status_history, app.service_info_requests,
    app.info_request_attachments, app.service_assignments, app.assignment_history, app.delivery_rounds,
    app.deliverables, app.files, app.conversations, app.chat_messages, app.chat_message_attachments,
    app.chat_read_markers, app.ratings, app.notifications, app.audit_log, app.security_events,
    app.otp_requests, app.refresh_tokens, app.user_action_tokens, app.user_devices, app.external_logins,
    app.notification_preferences, app.outbox_messages, app.notification_dispatches
    TO platform_retention;
GRANT UPDATE (current_assignment_id, current_freelancer_id, linked_design_service_id)
    ON app.project_services TO platform_retention;
GRANT UPDATE (full_name, user_name, normalized_user_name, email, normalized_email, mobile_e164,
              password_hash, security_stamp, status, status_changed_at, anonymized_at)
    ON app.users TO platform_retention;
GRANT UPDATE (district, address_text, location_lat, location_lng) ON app.projects TO platform_retention;
GRANT UPDATE (ip) ON app.consents TO platform_retention;
GRANT UPDATE (storage_deleted_at, delete_requested_at) ON app.files TO platform_retention;
GRANT INSERT ON app.audit_log, app.security_events TO platform_retention;   -- PROJECT_PURGED, ACCOUNT_ANONYMIZED
```

**(d) Storage parameters (DBA-17), in the creating migrations.**

```sql
ALTER TABLE app.project_services        SET (fillfactor = 90);
ALTER TABLE app.conversations           SET (fillfactor = 85);
ALTER TABLE app.chat_read_markers       SET (fillfactor = 85);
ALTER TABLE app.outbox_messages         SET (fillfactor = 80, autovacuum_vacuum_scale_factor = 0.02, autovacuum_vacuum_threshold = 1000);
ALTER TABLE app.notification_dispatches SET (fillfactor = 80, autovacuum_vacuum_scale_factor = 0.02, autovacuum_vacuum_threshold = 1000);
ALTER TABLE app.refresh_tokens          SET (autovacuum_vacuum_scale_factor = 0.05);
-- Hangfire queue tables: same autovacuum settings as the outbox; QueuePollInterval >= 15 s
```

**(e) Hangfire.** API and Worker: `UsePostgreSqlStorage(..., new() { SchemaName = "hangfire",
PrepareSchemaIfNecessary = false })`. The deploy pipeline installs/upgrades the Hangfire schema once, as
`platform_migrator`, right after `dotnet ef database update` (a small `Platform.Migrator hangfire-install` step that
runs Hangfire's install script). Job arguments hold ids only, no personal data; Hangfire's default expiry (24 h for
succeeded jobs) is kept (DBA-14).

**(f) CI/CD ownership check after every migration** (fails the pipeline if it returns rows):

```sql
SELECT n.nspname, c.relname, pg_get_userbyid(c.relowner) AS owner
FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname IN ('app','hangfire') AND pg_get_userbyid(c.relowner) <> 'platform_owner';
```

**Trigger (second line of defence, also protects against owner mistakes)**

```sql
CREATE OR REPLACE FUNCTION app.tg_append_only() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_ts  timestamptz;
    v_min interval;
BEGIN
    -- the only allowed exception (DBA-1): the retention purge. All four conditions must hold:
    --   1. DELETE (never UPDATE/TRUNCATE)   2. the session user is a member of platform_retention
    --   3. the purge procedure set the flag  4. the row is older than the configured period
    -- TG_ARGV[0] = time column, TG_ARGV[1] = policy_key in app.retention_policies
    IF TG_OP = 'DELETE'
       AND pg_has_role(session_user, 'platform_retention', 'MEMBER')
       AND current_setting('app.retention_purge', true) = 'on' THEN
        SELECT retain_for INTO v_min FROM app.retention_policies WHERE policy_key = TG_ARGV[1];
        v_ts := (to_jsonb(OLD) ->> TG_ARGV[0])::timestamptz;
        IF v_min IS NOT NULL AND v_ts < now() - v_min THEN       -- missing policy row = refuse (fail closed)
            RETURN OLD;
        END IF;
    END IF;
    RAISE EXCEPTION 'app.%: % is not allowed on an append-only table', TG_TABLE_NAME, TG_OP
        USING ERRCODE = '42501';   -- insufficient_privilege
END $$;

-- per table: arguments = (time column, policy key)
CREATE TRIGGER trg_service_status_history_append_only
    BEFORE UPDATE OR DELETE ON app.service_status_history
    FOR EACH ROW EXECUTE FUNCTION app.tg_append_only('occurred_at', 'PROJECT_CLOSED');
--   assignment_history ('occurred_at','PROJECT_CLOSED'), audit_log ('occurred_at','AUDIT_LOG'),
--   security_events ('occurred_at','SECURITY_EVENTS').
-- Project-tree rows are deleted by the purge only after the whole project is older than PROJECT_CLOSED
-- (the procedure checks projects.closed_at; the trigger checks the row age as a second line of defence).
-- Every row of a project tree (incl. its audit_log rows) happened before closed_at, so it is at least as old as
-- PROJECT_CLOSED when the project is purged: the plain age check is enough, no second flag is needed.
CREATE TRIGGER trg_service_status_history_no_truncate
    BEFORE TRUNCATE ON app.service_status_history
    FOR EACH STATEMENT EXECUTE FUNCTION app.tg_append_only();   -- always raises
```

`pg_has_role(session_user, ...)` is used instead of a login name, so the login can carry an environment suffix on a
managed service.

- The app never issues UPDATE/DELETE on these tables; EF Core entities for them are mapped with private setters and
  inserted only (an architecture test checks no `Update`/`Remove` on them).
- Only a superuser could disable the trigger. On a managed service the app/migrator roles are not superusers;
  `ALTER TABLE ... DISABLE TRIGGER` by the owner is detectable in the provider's audit log and in migration review.
- **Guarded-immutability triggers** (same idea, column-level): `trg_chat_messages_immutable`,
  `trg_ratings_immutable` (only the hide columns may change, once, from false to true), `trg_deliverables_frozen`
  (no INSERT/UPDATE/DELETE once the round is not DRAFT; INSERT covered since v1.1, DBA-11), `trg_catalog_services_guard`
  and the lookup `code` guards. The first three carry the same retention branch as `tg_append_only` (DELETE only for
  `platform_retention` + flag + age from `retention_policies('PROJECT_CLOSED')`).
- **Constraint triggers BR-01 / BR-03** (`trg_role_grants_client_exclusive`, `trg_freelancer_work_roles_min_one`) first
  lock the parent row (`PERFORM 1 FROM app.users WHERE id = NEW.user_id FOR UPDATE`, or `freelancer_profiles`), so
  concurrent changes for one user are serialized and no write skew is possible (DBA-11).
- History references users by id only; no personal data is copied into history rows (except free-text reasons, §6 P-9).

### 3.2 Concurrency (NFR-18)

- `project_services.xmin` is the concurrency token. The API returns it as `version` and requires it on every action
  (`POST /services/{id}/actions/*`). EF Core adds `WHERE id = @id AND xmin = @version`; 0 rows → `DbUpdateConcurrencyException`
  → 409 `status_changed`.
- `IWorkflowService` runs each transition in one transaction (`READ COMMITTED`): update the service, insert
  `service_status_history`, insert/update `service_assignments` + insert `assignment_history`, update `projects`
  (derived status, `work_started_at`), insert `outbox_messages`.
- **T-16 fan-out:** the design service is updated first, then the linked implementation services are loaded
  `ORDER BY id` and updated in that order (consistent lock order, no deadlocks). Each also uses its own `xmin`.
- **Partial unique indexes as safety nets:** one open assignment per service, one open info request, one draft round,
  one rating per service. If two requests race, the second one fails with a unique violation mapped to 409.
- `projects.status` updates use `projects.xmin` too; two services of the same project finishing at the same time
  retry once on conflict (derived value, safe to recompute).

### 3.3 Reference numbers (FR-25)

- Project reference assigned when the **draft is created**: `PRJ-{yyyy}-{n:000000}`, `yyyy` = year in Asia/Riyadh.
  Gaps from deleted drafts are accepted (references are not invoice numbers) **[TL?: or assign at submit]**.
- Counter: one row per (prefix, year) in `reference_counters`, incremented in the **same transaction** as the insert:

```sql
INSERT INTO app.reference_counters (counter_key, last_value)
VALUES (@key, 1)                         -- @key = 'PRJ-2026'
ON CONFLICT (counter_key) DO UPDATE SET last_value = app.reference_counters.last_value + 1
RETURNING last_value;
```

  The row lock serializes concurrent creations (≈1,000 projects/month, negligible contention); a rollback also rolls
  the counter back, so there are no gaps from failed inserts. No yearly DDL is needed (a PostgreSQL `SEQUENCE` per
  year was considered; it needs a new sequence every year and leaves gaps on rollback).
- Service reference: `UPDATE projects SET last_service_no = last_service_no + 1 ... RETURNING last_service_no` →
  `{projectRef}-S{nn}` (`S01`..`S99`; `CHECK (service_no BETWEEN 1 AND 99)`). Numbers are never reused, even when a
  draft service is removed.
- If a year exceeds 999,999 projects the format widens automatically (`n` is not truncated); `varchar(20)` allows it.

### 3.4 Anonymization (FR-10, NFR-13 PDPL)

Personal data is kept in a small set of columns so deletion never touches history:

| Table | Personal columns | On account deletion |
|---|---|---|
| `users` | full_name, email, normalized_email, mobile_e164, password_hash, security_stamp, user_name | `full_name = 'Deleted user'`, `user_name/normalized_user_name = id`, others NULL; `status = 'DELETED'`, `anonymized_at = now()` |
| `external_logins`, `refresh_tokens`, `user_action_tokens`, `user_devices`, `notification_preferences`, `notifications`, `chat_read_markers` | identifiers, tokens | **deleted** |
| `otp_requests` | destination | rows for the user's mobile/email **deleted** |
| `consents` | ip | ip → NULL (the consent fact is kept) |
| `projects` (owned) | district, address_text, location_lat/lng | NULL. Title, requirements, spaces and budget are kept (project data, not contact data) |
| `files` uploaded by the user that are referenced only by their draft projects | object | storage object deleted, row marked `storage_deleted_at` |
| History tables, `audit_log`, `security_events`, `chat_messages`, `ratings` | **none** (ids only; audit values masked; security events use `identifier_hash`) | **unchanged**: they show "Deleted user" through the users join |

- Runs in one transaction from `DELETE /me` after the FR-10 guard (no service in IN_PROGRESS, AWAITING_CLIENT,
  DELIVERED or REVISION), then writes `audit_log(ACCOUNT_ANONYMIZED)` and `security_events(ACCOUNT_DELETED)`.
- The same routine is used by the 5-year retention job for closed accounts (architecture §10).
- Data export (`GET /me/data-export`) reads the same column inventory.

### 3.5 EF Core mapping notes
- One `AppDbContext` (Identity user context) with `modelBuilder.HasDefaultSchema("app")`; one
  `IEntityTypeConfiguration<T>` per table, grouped by module folder.
- CHECK constraints via `builder.ToTable(t => t.HasCheckConstraint(...))`; partial indexes via `.HasFilter(...)`;
  INCLUDE columns via `.IncludeProperties(...)`; trigram indexes via `.HasMethod("gin").HasOperators("gin_trgm_ops")`;
  generated column via `.HasComputedColumnSql("...", stored: true)`.
- Triggers, functions, grants and roles via `migrationBuilder.Sql(...)` in dedicated migrations (with `Down`).
- `xmin`: `builder.Property(x => x.Version).IsRowVersion()` (Npgsql maps `uint` + IsRowVersion to `xmin`).
- Enums: `HasConversion<string>()` with UPPER_SNAKE names via a shared converter.
- Hangfire: `UsePostgreSqlStorage(..., new() { SchemaName = "hangfire" })`; not part of our migrations.

---

## 4. Seed data

Seeded with `HasData` and **fixed UUIDs** (so migrations are deterministic). Arabic names are drafts by the team, to be
approved by the client (OQ-11 answer). Seed rows have `created_by = NULL` (System).

### 4.1 Catalog services (FR-18, SRS §6.1)
| Order | Code | name_en | name_ar (draft) | Type | design_requirement |
|---|---|---|---|---|---|
| 10 | D-01 | Interior design (concept + layouts + 3D) | التصميم الداخلي (فكرة + مخططات + ثلاثي الأبعاد) | DESIGN | NONE |
| 20 | D-02 | Space planning / layout only | تخطيط المساحات / المخططات فقط | DESIGN | NONE |
| 30 | D-03 | 3D visualization / renders | التصور ثلاثي الأبعاد / الإظهار | DESIGN | NONE |
| 40 | D-04 | Interior consultation (site visit / advice) | استشارة التصميم الداخلي (زيارة موقع / مشورة) | DESIGN | NONE |
| 50 | D-05 | Furniture and décor selection (styling) | اختيار الأثاث والديكور (التنسيق) | DESIGN | NONE |
| 60 | D-06 | Kitchen design | تصميم المطابخ | DESIGN | NONE |
| 70 | D-07 | Lighting design | تصميم الإضاءة | DESIGN | NONE |
| 80 | D-08 | Landscape / outdoor design | تصميم اللاندسكيب / المساحات الخارجية | DESIGN | NONE |
| 110 | I-01 | Full fit-out (turnkey implementation) | التشطيب الكامل (تسليم مفتاح) | IMPLEMENTATION | REQUIRED |
| 120 | I-02 | Gypsum and ceiling works | أعمال الجبس والأسقف | IMPLEMENTATION | OPTIONAL |
| 130 | I-03 | Painting and wall finishes | الدهانات وتشطيبات الجدران | IMPLEMENTATION | OPTIONAL |
| 140 | I-04 | Flooring | الأرضيات | IMPLEMENTATION | OPTIONAL |
| 150 | I-05 | Joinery and carpentry (built-in units, doors) | النجارة والخزائن المدمجة والأبواب | IMPLEMENTATION | OPTIONAL |
| 160 | I-06 | Kitchen supply and installation | توريد وتركيب المطابخ | IMPLEMENTATION | REQUIRED |
| 170 | I-07 | Furniture installation and setup | تركيب وتجهيز الأثاث | IMPLEMENTATION | OPTIONAL |
| 180 | I-08 | Lighting and electrical finishing | تشطيبات الإضاءة والكهرباء | IMPLEMENTATION | OPTIONAL |

Descriptions (AR/EN) are left NULL until the client provides them.

### 4.2 Lookups (SRS §6.3)
**property_types:** APARTMENT شقة · VILLA فيلا · DUPLEX دوبلكس · FLOOR_ROOF_ANNEX دور / ملحق علوي · OFFICE مكتب ·
RETAIL_SHOP محل تجاري · RESTAURANT_CAFE مطعم / مقهى · CLINIC عيادة · HOTEL_HOSPITALITY فندق / ضيافة · OTHER أخرى.

**design_styles:** MODERN حديث · CONTEMPORARY معاصر · CLASSIC كلاسيكي · NEO_CLASSIC نيوكلاسيك · MINIMALIST
بسيط (مينيمال) · INDUSTRIAL صناعي · SCANDINAVIAN إسكندنافي · ARABIC_ISLAMIC عربي / إسلامي · NAJDI نجدي ·
HEJAZI حجازي · BOHEMIAN بوهيمي · OTHER أخرى.

**space_types:** LIVING_ROOM غرفة معيشة · MAJLIS_MEN مجلس رجال · MAJLIS_WOMEN مجلس نساء · DINING غرفة طعام ·
BEDROOM غرفة نوم · MASTER_BEDROOM غرفة نوم رئيسية · KITCHEN مطبخ · BATHROOM دورة مياه · ENTRANCE مدخل ·
OFFICE_ROOM غرفة مكتب · MAID_DRIVER_ROOM غرفة خادمة / سائق · OUTDOOR_GARDEN مساحة خارجية / حديقة · OTHER أخرى.
(The SRS "majlis (men / women)" is split into two rows so a project can list both.)

**cities (initial, admins extend):** RIYADH الرياض · JEDDAH جدة · MAKKAH مكة المكرمة · MADINAH المدينة المنورة ·
DAMMAM الدمام · KHOBAR الخبر · DHAHRAN الظهران · AL_AHSA الأحساء · JUBAIL الجبيل · TAIF الطائف · ABHA أبها ·
KHAMIS_MUSHAIT خميس مشيط · TABUK تبوك · BURAIDAH بريدة · UNAIZAH عنيزة · HAIL حائل · JAZAN جازان · NAJRAN نجران ·
AL_BAHA الباحة · YANBU ينبع · SAKAKA سكاكا · ARAR عرعر · AL_KHARJ الخرج · QATIF القطيف · HAFAR_AL_BATIN حفر الباطن.

### 4.3 Not seeded by migrations
- **First admin:** created at deployment by a one-off bootstrap command (`Platform.Api seed-admin --email ...`) that
  creates the user + `role_grants(ADMIN)` and sends an invitation email. **No password in migrations or seed code.**
  Dev/staging: a demo admin created by the same command with a password from user-secrets / environment.
- `reference_counters`: rows are created on first use.
- Dev-only demo data (clients, freelancers, projects) is a separate `DevSeeder` that never runs in production.

---

