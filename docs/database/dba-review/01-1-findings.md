<!-- Part 1 of 2 of dba-review.md (database/dba-review.md). Contents: ../dba-review.md -->
## 1. Findings

Severity: **Blocking** = design cannot be built as is · **Major** = must change before the first migration ·
**Minor** = should change, or accept with a reason · **Info** = confirmation or note, no change required.

### DBA-1 · Major · Retention: the 5-year purge is impossible with the current triggers and FKs
**Where:** `app.tg_append_only()` (§3.1), `trg_chat_messages_immutable`, `trg_ratings_immutable`,
`trg_deliverables_frozen`, all `ON DELETE RESTRICT` FKs to `projects` / `project_services`, `audit_log.project_id`.

The client said data is kept 5 years (OQ-6). I read this as **"kept for 5 years, then removed"** (PDPL data
minimisation; **[ASSUMPTION, to confirm with the PO / PDPL counsel]**). Today, only `security_events` has a purge
exception. History, audit, chat, ratings and deliverables can never be deleted, and FK `RESTRICT` blocks deleting
their projects. In 2031 the purge would need a trigger change in production under pressure.

**Fix:** one guarded exception in every protection trigger, driven by trigger arguments (time column + retention
age), allowed only for the retention role **and** only when the purge procedure sets a session flag:

```sql
CREATE OR REPLACE FUNCTION app.tg_append_only() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_ts timestamptz;
BEGIN
    -- TG_ARGV[0] = time column, TG_ARGV[1] = retention age, e.g. ('occurred_at', '5 years')
    IF TG_OP = 'DELETE'
       AND pg_has_role(session_user, 'platform_retention', 'MEMBER')
       AND current_setting('app.retention_purge', true) = 'on' THEN
        v_ts := (to_jsonb(OLD) ->> TG_ARGV[0])::timestamptz;
        IF v_ts < now() - TG_ARGV[1]::interval THEN
            RETURN OLD;
        END IF;
    END IF;
    RAISE EXCEPTION 'app.%: % is not allowed on an append-only table', TG_TABLE_NAME, TG_OP
        USING ERRCODE = '42501';
END $$;

CREATE TRIGGER trg_service_status_history_append_only
    BEFORE UPDATE OR DELETE ON app.service_status_history
    FOR EACH ROW EXECUTE FUNCTION app.tg_append_only('occurred_at', '5 years');
-- assignment_history ('occurred_at','5 years'), audit_log ('occurred_at','5 years'),
-- security_events ('occurred_at','24 months', see DBA-12). TRUNCATE triggers unchanged (always raise).
```

- Add the same first branch to `trg_chat_messages_immutable` (`created_at`, 5 years), `trg_ratings_immutable`
  (`created_at`, 5 years) and `trg_deliverables_frozen` (`created_at`, 5 years).
- Use `pg_has_role(...)` instead of `session_user = 'platform_retention'`, so the login can have a different name per
  environment (managed services often add suffixes).
- Add a purge procedure (Worker, `platform_retention` connection, one project per transaction, nightly batch of
  ≤ 200 projects). The order and grants are in §3.2.
- **Ratings:** purging a project also purges its ratings, so a freelancer's average covers the last 5 years only.
  **[PO decision]** If ratings must survive, make `ratings.project_service_id`/`project_id` nullable with
  `ON DELETE SET NULL` and keep only stars, freelancer and date.

### DBA-2 · Major · Object ownership and default privileges do not work as written
**Where:** §3.1 role script.

`ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner` only applies to objects **created by `platform_owner`**. The
migrator logs in as `platform_migrator`, which is only a member, so new tables are owned by `platform_migrator` and
`platform_app` gets **no** rights on them. The first deploy would fail. Also: default privileges cover tables only, not
sequences (`user_claims.id serial`), and Hangfire creates its own schema at start-up. With the current grants it can't
(or the app role would need `CREATE` on the database).

**Fix:**
```sql
-- once per environment, by the provider's admin user (not in EF migrations)
CREATE ROLE platform_owner     NOLOGIN;
CREATE ROLE platform_migrator  LOGIN IN ROLE platform_owner;   -- password from the secret manager
CREATE ROLE platform_app       LOGIN;
CREATE ROLE platform_retention LOGIN;
CREATE ROLE platform_readonly  LOGIN;
ALTER ROLE platform_migrator SET role = 'platform_owner';      -- every object it creates is owned by platform_owner
CREATE SCHEMA app      AUTHORIZATION platform_owner;
CREATE SCHEMA hangfire AUTHORIZATION platform_owner;
REVOKE ALL ON DATABASE platform FROM PUBLIC;
GRANT CONNECT ON DATABASE platform TO platform_app, platform_retention, platform_readonly, platform_migrator;

-- in the first EF migration (runs as platform_owner)
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app, hangfire
    GRANT USAGE, SELECT ON SEQUENCES TO platform_app;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA hangfire
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO platform_app;
GRANT USAGE ON SCHEMA hangfire TO platform_app;
```
- Hangfire: API and Worker use `PrepareSchemaIfNecessary = false`. The migration step installs or upgrades the Hangfire
  schema once, running as `platform_migrator`.
- CI/CD check after every migration (fails the pipeline if not empty):
  ```sql
  SELECT n.nspname, c.relname, pg_get_userbyid(c.relowner) AS owner
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
  WHERE n.nspname IN ('app','hangfire') AND pg_get_userbyid(c.relowner) <> 'platform_owner';
  ```
- The append-only `REVOKE`s must be repeated in any later migration that creates an append-only table (add a checklist
  item to the migration review).

### DBA-3 · Major · FK columns without an index on tables that are deleted from
**Where:** several tables. §0 says every FK used in a join or cascade is indexed, but these are not (the leading index
column is different, or there is no index):

| Delete that triggers the check | Referencing column (no usable index) | Proposed index |
|---|---|---|
| Draft project delete (FR-24) | `service_assignments.project_id` | `ix_service_assignments__project (project_id)` |
| Draft project delete | `assignment_history.project_id` | `ix_ah__project (project_id)` |
| Draft project delete | `ratings.project_id` | `ix_ratings__project (project_id)` |
| Draft project delete | `audit_log.project_id` | `ix_audit_log__project (project_id) WHERE project_id IS NOT NULL` |
| Draft project delete (SET NULL) | `notifications.project_id` | `ix_notifications__project (project_id) WHERE project_id IS NOT NULL` |
| Draft service delete (cascade) | `notifications.project_service_id` | `ix_notifications__service (project_service_id) WHERE project_service_id IS NOT NULL` |
| Draft service delete | `service_status_history.triggered_by_service_id` | `ix_ssh__triggered_by (triggered_by_service_id) WHERE triggered_by_service_id IS NOT NULL` |
| Outbox purge (CASCADE, 30 days) | `notification_dispatches.outbox_message_id` | `ix_notification_dispatches__outbox (outbox_message_id)` |
| Refresh-token purge (self FK SET NULL) | `refresh_tokens.replaced_by_id` | `ix_refresh_tokens__replaced_by (replaced_by_id) WHERE replaced_by_id IS NOT NULL` |
| Device delete (SET NULL) | `refresh_tokens.device_id` | `ix_refresh_tokens__device (device_id) WHERE device_id IS NOT NULL` |
| Retention purge (DBA-1) | `service_status_history.assignment_id` | `ix_ssh__assignment (assignment_id) WHERE assignment_id IS NOT NULL` |
| Retention purge | `assignment_history.status_history_id` | `ix_ah__status_history (status_history_id) WHERE status_history_id IS NOT NULL` |
| Retention purge | `project_services.current_assignment_id` | `ix_project_services__current_assignment (current_assignment_id) WHERE current_assignment_id IS NOT NULL` |

Without them every draft deletion and every purge batch scans `notifications` (≈1–3 M rows), `refresh_tokens`
(≈0.3–1 M) and the history tables once **per deleted row**. A purge of 10,000 refresh tokens becomes 10,000 sequential
scans.

Also replace `ix_refresh_tokens__user_active (user_id) WHERE revoked_at IS NULL` with a full `(user_id)` index:
anonymization deletes **all** of a user's tokens, including revoked ones.

### DBA-4 · Major · Outbox: messages in PROCESSING are never picked up again after a worker crash
**Where:** `outbox_messages`: status `PROCESSING` + `locked_until`, index `ix_outbox_messages__due ... WHERE status IN
('PENDING','FAILED')`.

If a worker claims a message (`PROCESSING`) and crashes or is redeployed, nothing re-selects it: the due index and the
poll ignore `PROCESSING`. The notification is lost silently, which breaks NFR-17.

**Fix (simpler lease):** drop `locked_until` and use `next_attempt_at` as the lease expiry.
```sql
CREATE INDEX ix_outbox_messages__due ON app.outbox_messages (next_attempt_at)
    WHERE status IN ('PENDING','FAILED','PROCESSING');

-- poll (one transaction)
SELECT id FROM app.outbox_messages
WHERE status IN ('PENDING','FAILED','PROCESSING') AND next_attempt_at <= now()
ORDER BY next_attempt_at
LIMIT 50
FOR UPDATE SKIP LOCKED;
-- claim: status = 'PROCESSING', attempts = attempts + 1, next_attempt_at = now() + interval '5 minutes'
```
A crashed claim becomes due again after 5 minutes. `attempts` limits retries (→ `DEAD`). Use the same pattern for
`notification_dispatches` if the worker sends outside the claiming transaction. The provider idempotency key makes a
second send safe.

### DBA-5 · Major · Arabic search: database locale and Arabic normalization
**Where:** `ix_projects__title_trgm`, `ix_users__full_name_trgm`, lookup `uq_<table>__name_ar`, database creation.

1. `pg_trgm` only extracts trigrams from characters the database **LC_CTYPE** classifies as letters. A database created
   with `LC_CTYPE = C` (a common default with some tools) silently ignores Arabic letters: Arabic search returns
   nothing. LC_CTYPE is fixed when the database is created and cannot be changed later without a dump/restore.
2. Arabic users type the same word in different ways (أ/إ/آ/ا, ى/ي, ة/ه, tashkeel, tatweel ـ). Without normalization,
   "مؤسسة" and "موسسه" do not match, and `uq_<table>__name_ar` lets near-duplicate names through.

**Fix:**
- Create the database with `ENCODING 'UTF8'`, `LC_COLLATE`/`LC_CTYPE = 'en_US.UTF-8'` (or the PG 17 builtin
  `C.UTF-8` provider). Acceptance test: `SELECT show_trgm('مجلس رجال');` returns trigrams, not `{}`.
- Add an immutable normalization function and stored generated search columns, and put the trigram indexes on them:
```sql
CREATE FUNCTION app.normalize_search(t text) RETURNS text
LANGUAGE sql IMMUTABLE PARALLEL SAFE
RETURN lower(regexp_replace(translate(t, 'أإآٱىةـ', 'ااااية'), '[ً-ٰٟ]', '', 'g'));
-- translate: hamza/madda alef forms → ا, ى → ي, ة → ه, tatweel removed; regexp removes tashkeel

ALTER TABLE app.projects ADD COLUMN title_search text
    GENERATED ALWAYS AS (app.normalize_search(title)) STORED;
CREATE INDEX ix_projects__title_search_trgm ON app.projects USING gin (title_search gin_trgm_ops);
-- same for users.full_name → full_name_search; lookups: uq_<table>__name_ar on (app.normalize_search(name_ar))
```
  EF Core: `HasComputedColumnSql("app.normalize_search(title)", stored: true)`. The query normalizes the search term in
  C# with the same rules (or calls the function).

### DBA-6 · Major · Denormalized `project_id` / `project_service_id` copies are not checked
**Where:** `service_assignments.project_id`, `service_status_history.project_id`, `assignment_history.project_id` and
`.project_service_id`, `ratings.project_id`, `deliverables.project_service_id`, and `project_services.current_assignment_id`.

These copies are useful (timelines, DA-02), but nothing guarantees they match their parent. `CanViewProject` (DA-02)
reads `service_assignments.(freelancer_id, project_id)`: a wrong `project_id` would give a freelancer access to
**another client's project**. The database can guarantee consistency at almost no cost with composite FKs:

```sql
ALTER TABLE app.project_services   ADD CONSTRAINT uq_project_services__id_project   UNIQUE (id, project_id);
ALTER TABLE app.service_assignments ADD CONSTRAINT uq_service_assignments__id_service UNIQUE (id, project_service_id);
ALTER TABLE app.delivery_rounds    ADD CONSTRAINT uq_delivery_rounds__id_service    UNIQUE (id, project_service_id);

-- replace the single-column FKs by composite ones (RESTRICT):
-- service_assignments   (project_service_id, project_id)  → project_services (id, project_id)
-- service_status_history(project_service_id, project_id)  → project_services (id, project_id)
-- assignment_history    (project_service_id, project_id)  → project_services (id, project_id)
-- assignment_history    (assignment_id, project_service_id) → service_assignments (id, project_service_id)
-- ratings               (project_service_id, project_id)  → project_services (id, project_id)
-- deliverables          (delivery_round_id, project_service_id) → delivery_rounds (id, project_service_id)
-- project_services      (current_assignment_id, id)       → service_assignments (id, project_service_id)
--                       DEFERRABLE INITIALLY DEFERRED (MATCH SIMPLE: skipped while current_assignment_id IS NULL)
```
The existing indexes leading with `project_service_id` / `delivery_round_id` serve these FKs. EF Core:
`HasOne(...).WithMany().HasForeignKey(x => new { x.ProjectServiceId, x.ProjectId }).HasPrincipalKey(p => new { p.Id, p.ProjectId })`.
Also check in code that `current_freelancer_id` equals the current assignment's `freelancer_id` (or add
`freelancer_id` to the composite FK above with a 3-column unique).

### DBA-7 · Minor · `xmin` changes on bookkeeping updates and gives spurious 409s
**Where:** `project_services.last_client_reminder_at` (reminder job every 15 min), `users.last_sign_in_at`.

Any UPDATE changes `xmin`. When the N-21 reminder job stamps `last_client_reminder_at`, the client's cached `version`
becomes stale and their next action (accept / request revision) gets `409 status_changed` even though nothing changed.
**Fix:** move reminder markers out of `project_services` into `service_reminders (project_service_id PK, kind,
last_sent_at)`. `service_assignments.last_reminder_at` can stay: it has no concurrency token. For `users`, accept the rare
admin-edit conflict, or keep `last_sign_in_at` in `security_events` only.

### DBA-8 · Minor · History order inside one transaction is not stable
**Where:** `service_status_history`, `assignment_history` (`occurred_at DEFAULT now()`).

`now()` is the transaction start time, so all rows of one transaction (T-16 + T-06/T-07 fan-out, assignment +
status rows) have the **same** `occurred_at`. `Guid.CreateVersion7()` is not monotonic within a millisecond, so
ordering by `id` does not break ties reliably either. **Fix:** add `seq bigint GENERATED ALWAYS AS IDENTITY` to both
history tables (and `audit_log`). Timeline indexes become `(project_service_id, seq)` and `(project_id, seq)`, and
the API orders by `seq`. Alternatively, set `occurred_at = clock_timestamp()` as the default (weaker).

### DBA-9 · Minor · Redundant or low-value indexes
| Index | Issue | Proposal |
|---|---|---|
| `ix_project_services__project (project_id, service_no)` | Same columns as `uq_project_services__project_no` | **Drop** |
| `ix_service_assignments__freelancer_project_open` (partial) | Subset of `..._freelancer_project_all`; ≤ a few hundred rows per freelancer | **Drop**; change `_all` to `(freelancer_id, project_id) INCLUDE (state)` |
| `ix_users__status` | 3 values on ≤ 45k rows; lists filter by role first | **Drop** (planner will not use it) |
| `ix_projects__reference_trgm` | References are structured (`PRJ-2026-000123`); exact/prefix match is enough | **Drop**; search reference with `=` or `LIKE 'PRJ-2026-0001%'` on the unique btree (`varchar_pattern_ops` if prefix search is kept) |
| `ix_files__sha256` (full) | Used only for infected-file forensics | Make partial: `WHERE scan_status = 'INFECTED'` |
| `ix_freelancer_work_roles__role` | ≤ 400 rows | Optional; harmless |

`project_services` has 15 indexes. That is acceptable at this volume, but each new one needs a named query.

### DBA-10 · Minor · Purge jobs have no time index
| Table | Purge rule | Proposed index |
|---|---|---|
| `notifications` | created_at > 12 months | `ix_notifications__created (created_at)` as **BRIN** |
| `otp_requests` | created_at > 30 days (DBA-12) | `ix_otp_requests__created (created_at)` (btree, small table) |
| `security_events` | occurred_at > 24 months | Replace btree `ix_security_events__time` with **BRIN** `(occurred_at)` (append-only, time-correlated, ~1/1000 the size). Keep a btree only if the admin log screen sorts by time without other filters; then keep the btree and skip BRIN |
| `audit_log` | occurred_at > 5 years | Existing `ix_audit_log__time` serves it |
| `user_action_tokens` | expires_at + 30 days (DBA-14) | `ix_user_action_tokens__expires (expires_at)` |
| `outbox_messages` `DEAD` | 90 days | Existing `ix_outbox_messages__dead` serves it |

Purges always run in batches (`DELETE ... WHERE id IN (SELECT id ... LIMIT 5000)`), outside business hours (Asia/Riyadh),
with a pause between batches.

### DBA-11 · Minor · Trigger gaps and races
1. `trg_deliverables_frozen` is `BEFORE UPDATE OR DELETE`: a deliverable can still be **inserted** into a DELIVERED
   round. Make it `BEFORE INSERT OR UPDATE OR DELETE` and check `NEW.delivery_round_id` on INSERT/UPDATE.
2. `trg_role_grants_client_exclusive` and `trg_freelancer_work_roles_min_one` (kept by ER-11) are open to **write skew**
   under READ COMMITTED. Two concurrent transactions each see the other's row as absent (or still present) and both
   commit. Fix: the trigger first locks the parent row: `PERFORM 1 FROM app.users WHERE id = NEW.user_id FOR UPDATE;`
   (or `freelancer_profiles` for work roles). Concurrent changes for the same user are then serialized.
3. `trg_catalog_services_guard` uses `ix_project_services__catalog`: keep that index (do not drop it with DBA-9).

### DBA-12 · Minor · `security_events` 5-year retention is long for IP and user agent
`security_events` holds IP and user agent. It is append-only, so it cannot be anonymized. Five years is hard to justify
under PDPL minimization for brute-force analysis. **Proposal:** 24 months, which covers the annual security review and
most incident investigations **[PDPL counsel to confirm]**. Also shorten `otp_requests` to **30 days**: the daily cap
needs 24 h, and the durable fact is in `security_events`. Both values go in the trigger arguments (DBA-1) and the
retention job configuration.

### DBA-13 · Minor · Personal data of a deleted user stays in other users' notifications
`notifications.params` holds "references, titles, names". Anonymization deletes only the **deleted user's own**
notifications. Their name stays in the counterpart's inbox (e.g. the freelancer's "Client X approved…") for up to 12
months. **Fix:** store ids in `params` (`{"clientId": "..."}`) and resolve names when the notification is read (the
"Deleted user" join already exists). Otherwise, accept the risk and state it in the privacy policy, together with P-9.

### DBA-14 · Minor · Retention gaps
Rows with no retention rule today:
- `user_action_tokens`: delete when consumed or expired + 30 days.
- `user_devices`: delete when `disabled_at` + 30 days, or `last_seen_at` older than 180 days.
- `outbox_messages` with `DEAD`: 90 days, after the alert is handled.
- **Draft projects** never submitted: delete after 12 months without changes (`updated_at`), with an in-app notice
  30 days before **[PO to confirm]**.
- **Files of deleted drafts:** `files.project_id` becomes NULL (`SET NULL`) but `attached_at` stays set, so the
  24-h orphan cleanup (`attached_at IS NULL`) never picks them up and the objects stay forever. Fix: the draft-delete
  command marks its files for deletion (`attached_at = NULL` or a `delete_requested_at` column), and the orphan index
  covers them.
- `hangfire` schema: keep the Hangfire defaults (succeeded jobs expire after 24 h). Job arguments must contain ids
  only, no personal data.

### DBA-15 · Minor · Small constraint additions
- Positive values: `delivery_rounds.round_no > 0`, `delivery_rounds.revision_no IS NULL OR revision_no > 0`,
  `chat_messages.seq > 0`, `conversations.last_message_seq >= 0`, `chat_read_markers.last_read_seq >= 0` and
  `digest_notified_seq >= 0`, `attempts >= 0` on `outbox_messages`, `notification_dispatches` and
  `user_action_tokens`, `display_order >= 0`.
- `outbox_messages.event_code`: the CHECK regex `'^N-[0-2][0-9]$'` contradicts the note "internal events, e.g.
  `FILE_UPLOADED`". Use `CHECK (event_code ~ '^(N-[0-2][0-9]|[A-Z][A-Z0-9_]{2,59})$')`.
- `uq_role_grants__active`: replace the `COALESCE(..., '0000…')` expression with PG 15+
  `UNIQUE NULLS NOT DISTINCT (user_id, role, organization_id) WHERE revoked_at IS NULL` (as a unique index; Npgsql
  `.AreNullsDistinct(false)`). This is clearer, and it avoids a magic UUID.
- `service_status_history.from_status`: add `CHECK (from_status IS DISTINCT FROM to_status OR transition_code IN (...))`
  only if a self-transition is never legal. **[TL to confirm]**, otherwise skip.

### DBA-16 · Minor · Per-role session limits and read-only access to personal data
```sql
ALTER ROLE platform_app       SET statement_timeout = '15s';
ALTER ROLE platform_app       SET idle_in_transaction_session_timeout = '30s';
ALTER ROLE platform_app       SET lock_timeout = '5s';
ALTER ROLE platform_migrator  SET lock_timeout = '5s';         -- a migration waits at most 5 s for a lock, then fails and retries, instead of blocking traffic
ALTER ROLE platform_retention SET statement_timeout = '5min';
ALTER ROLE platform_readonly  SET statement_timeout = '60s';
ALTER ROLE platform_readonly  SET default_transaction_read_only = on;
ALTER ROLE platform_app       CONNECTION LIMIT 120;            -- sized in §6
ALTER ROLE platform_readonly  CONNECTION LIMIT 5;
```
`platform_readonly` (support/reporting) currently reads `users.email`, `mobile_e164`, `projects.address_text`, chat
bodies, etc. Give it access through views that mask contact data (`v_support_users` etc.) and revoke direct `SELECT`
on `users`, `external_logins`, `consents`, `security_events`. Unmasked access only through the API's admin screens
(logged).

### DBA-17 · Minor · Storage parameters for frequently updated and queue tables
```sql
ALTER TABLE app.project_services        SET (fillfactor = 90);
ALTER TABLE app.conversations           SET (fillfactor = 85);   -- last_message_seq updated per message (HOT)
ALTER TABLE app.chat_read_markers       SET (fillfactor = 85);
ALTER TABLE app.outbox_messages         SET (fillfactor = 80, autovacuum_vacuum_scale_factor = 0.02, autovacuum_vacuum_threshold = 1000);
ALTER TABLE app.notification_dispatches SET (fillfactor = 80, autovacuum_vacuum_scale_factor = 0.02, autovacuum_vacuum_threshold = 1000);
ALTER TABLE app.refresh_tokens          SET (autovacuum_vacuum_scale_factor = 0.05);
```
Do **not** index `conversations.last_message_seq` / `last_message_at`, so message inserts stay HOT updates. Hangfire
queue tables: same autovacuum settings, and `QueuePollInterval` ≥ 15 s.

### DBA-18 · Info · ER-4 (partial unique for BR-05) confirmed
`CREATE UNIQUE INDEX uq_project_services__project_catalog ON app.project_services (project_id, catalog_service_id)
WHERE status <> 'CANCELLED';` This is correct. A cancelled service leaves the index, and a re-request is accepted.
Keep `ix_project_services__catalog` for the FK and the FR-19 trigger.

### DBA-19 · Info · Points confirmed without change
- **UUIDv7 from the app** (`Guid.CreateVersion7()`): Npgsql writes the RFC byte order, so the stored value sorts by
  time and btree inserts stay right-leaning. Keep it. PG 18's `uuidv7()` is not needed.
- **P-10 generated column in a composite FK:** supported by PostgreSQL 12+ with `ON DELETE RESTRICT/NO ACTION`
  (`SET NULL`/`SET DEFAULT` are not allowed on a generated column, and the design does not use them). Prove it in the
  first migration as ER-10 says.
- **P-14 single `app` schema:** fine at this size.
- **Audit FK columns** (`created_by`, `updated_by`, `granted_by`, `status_changed_by`, …) are intentionally **not
  indexed**: users are never deleted, so no FK check runs on the referencing side. Write this exception into §0 "FK
  indexes".
- `reference_counters` with `INSERT … ON CONFLICT DO UPDATE` is correct and contention-free at 1,000 projects/month.
- Types: `numeric(14,2)` SAR, `timestamptz` UTC, `date` for the expected completion date, `varchar(n)` = characters
  (not bytes, so it is safe for Arabic), E.164 CHECK, `inet`: all correct.
- `v_freelancer_overview` as a plain view: fine for 200 freelancers (≈ 1 ms aggregation per freelancer page).
- `xmin` survives HA failover and in-place major upgrades (`pg_upgrade`). A logical dump/restore resets it, which
  causes one round of 409s; acceptable.

### DBA-20 · Info · Partitioning is not needed in Phase 1
At the volumes in §2, the largest table is under 5 GB after 5 years. Batched DELETE purges are fast at that size.
Partitioning would complicate the append-only triggers, the FKs and EF Core for no gain. **Revisit** at the yearly
health report if any table goes over **50 GB or 100 M rows**, or if a monthly purge batch takes longer than 30 min.
The first candidates would be `security_events`, `chat_messages` and `notifications`, all range-partitioned on their
time column. UUIDv7 keys and the time columns already allow that later.

### DBA-21 · Info · P-15 index validation plan (build phase)
Generate a **5-year dataset** (§2 volumes, Arabic/English text mix) in staging. Then run `EXPLAIN (ANALYZE, BUFFERS)`
on: client project list, admin project list with filters + trigram search (AR and EN), admin queue (FR-35), freelancer
dashboard, service timeline (FR-66), chat page `?before=` and unread counters for a user with 20 projects,
`v_freelancer_overview`, notification list + unread count, outbox poll. Target: every query ≤ 50 ms at the database
(keeps the 2 s NFR-06 budget safe). Results go in `docs/dba/tuning.md`.

---

