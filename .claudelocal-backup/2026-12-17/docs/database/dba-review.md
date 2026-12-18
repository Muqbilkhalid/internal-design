# DBA review of the database design (Phase 1)

| Item | Value |
|---|---|
| Reviewed | `docs/database/erd.md` v0.9 (2026-12-17) |
| Against | `docs/architecture/erd-review.md` (Tech Lead, ER-1..ER-17), `docs/architecture/architecture.md` v1.0 §2, §4, §7, §8, §10.1, `docs/analysis/srs-v0.2.md` §8 (NFR-06/07/08/13/14/21), §9 (AUD-01..08), §10, client answers in `open-questions.md` (OQ-6: Saudi cloud region, data kept **5 years**, year 1 = 5,000 clients, 200 freelancers, 1,000 projects/month) |
| Reviewer | DBA |
| Date | 2026-12-17 |
| Target | PostgreSQL 17 (managed, KSA region), EF Core 10 + Npgsql |
| Verdict | **Approved with changes.** No Blocking finding. The **6 Major findings (DBA-1..DBA-6) must be resolved in the ERD before the first migration is written** (M4 t2). Minor findings should be resolved in the same pass or accepted with a reason. |

Scope: design review only. I did not edit `erd.md`; the backend developer applies the fixes and fills in the
"Resolution" column in §7. I have no access to any database; all SQL below is a proposal for the migrations.

Overall, this is a strong design: snake_case naming, `timestamptz` in UTC, `numeric(14,2)` for SAR, CHECK-based enums,
partial unique indexes for the business rules (BR-05/06, one open info request, one draft round, one rating), DB-enforced
append-only history, and an anonymization model that keeps personal data in a few columns. The findings are mostly
about what happens in year 2 to year 5: purging, FK indexes for deletes, and operating roles.

---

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

## 2. Volumes and growth (NFR-07)

**Assumptions** (only the year-1 numbers come from the client; the rest are **[ASSUMPTION]**): 1,000 projects/month in
year 1, **+30 % per year** after that (year 5 ≈ 2,860/month), so ≈ 108k projects in 5 years. Per project: 2 services,
4 spaces, 5 references, 60 chat messages, ~30 files. Per service: 10 status changes, 1.5 assignments, 4 assignment
events, 2 delivery rounds × 5 deliverables. Users: 5,000 new clients in year 1 with the same growth (≈ 45k accounts in 5
years). About 1,000 daily active users in year 1 (15-min access token, refresh rotated on each use). Sizes include
indexes and TOAST, without bloat.

| Table | Rows, end of year 1 | Rows, end of year 5 | Size, year 1 | Size, year 5 | Notes |
|---|---|---|---|---|---|
| `users` (+ `role_grants`) | 5.3k | 45k | 10 MB | 90 MB | Trigram index included |
| `projects` | 12k | 110k | 25 MB | 220 MB | Text up to 5,000 chars |
| `project_spaces` / `project_references` | 48k / 60k | 440k / 550k | 37 MB | 330 MB | |
| `project_services` | 24k | 220k | 30 MB | 265 MB | 15 indexes |
| `service_status_history` | 240k | 2.2 M | 130 MB | 1.2 GB | Append-only |
| `service_assignments` / `assignment_history` | 36k / 96k | 330k / 870k | 80 MB | 700 MB | |
| `delivery_rounds` / `deliverables` | 48k / 240k | 440k / 2.2 M | 170 MB | 1.5 GB | |
| `files` (metadata) | 360k | 3.3 M | 270 MB | 2.5 GB | Objects in storage, see below |
| `chat_messages` (+ attachments) | 720k | 6.5 M | 330 MB | 2.9 GB | |
| `notifications` (12-month window) | ≈ 1.2 M | ≈ 3.4 M | 540 MB | 1.5 GB | Steady state |
| `outbox_messages` (30 days) | ≈ 100k | ≈ 290k | 60 MB | 175 MB | Steady state |
| `notification_dispatches` (30 days) | ≈ 300k | ≈ 870k | 150 MB | 435 MB | Steady state |
| `security_events` | 1.1 M | 8.5 M (5 y) / ≈ 5 M (24 months) | 600 MB | 4.7 GB / 2.7 GB | Largest table; DBA-12 |
| `refresh_tokens` (expiry + 7 days) | ≈ 300k | ≈ 900k | 150 MB | 450 MB | High churn |
| `otp_requests` | ≈ 30k (30 days) | ≈ 90k | 15 MB | 40 MB | |
| `audit_log` | 20k | 150k | 20 MB | 150 MB | |
| `hangfire` schema | small | small | ≤ 200 MB | ≤ 200 MB | Expiring job data |
| **Total database** | | | **≈ 2.7 GB (≈ 3.5 GB with bloat)** | **≈ 15–17 GB (≈ 20–23 GB with bloat)** | |

- **Write rate:** ≈ 35k rows/day in year 1 (≈ 0.4 rows/s on average, peaks below 20/s). This is far below what a small
  instance handles.
- **WAL:** ≈ 0.5–1 GB/day in year 1, ≈ 2–3 GB/day in year 5. That gives 7-day PITR storage of ≈ 7 GB, then ≈ 20 GB.
- **Sensitivity:** if growth is ×2 per year instead of +30 %, the 5-year totals are ≈ 3.4× larger (≈ 60–75 GB). Still no
  partitioning needed (DBA-20).
- **Object storage (for DevOps, not the database):** ≈ 360k files/year × ~5 MB average **[ASSUMPTION]** ≈ **1.8 TB in
  year 1**, ≈ 16 TB in 5 years before retention, plus noncurrent versions (30 days). This drives storage and backup cost
  far more than the database does.
- **Partitioning in Phase 1: no** (DBA-20).

---

## 3. Retention plan (answer to ERD P-8)

### 3.1 Rules
Interpretation **[ASSUMPTION, PO + PDPL counsel to confirm]**: "data kept 5 years" means business records are kept **5
years after the project is closed** (COMPLETED/CANCELLED). Then they are purged. Personal data of closed accounts is
anonymized. Technical data is kept only as long as it is useful.

| Data | Kept | Then | Mechanism |
|---|---|---|---|
| Closed project and everything under it: services, history, assignments, info requests, rounds, deliverables, references, chat, read markers, ratings (**[PO]**, DBA-1), project `audit_log` rows, files (rows + objects) | 5 years after `projects.closed_at` | **Purged** | Nightly purge procedure (§3.2), `platform_retention` |
| Draft project never submitted | 12 months after last change | Purged (with a 30-day notice) **[PO]** | Same job |
| `users` deleted by the user (FR-10) | — | **Anonymized immediately** (§3.4 of the ERD) | `DELETE /me` |
| `users` DEACTIVATED, or no sign-in for 5 years and no open project | 5 years | **Anonymized** (same routine) | Retention job |
| `consents` | Life of the account + 5 years | Kept after anonymization (ids only, `ip` = NULL) | — |
| `audit_log` (non-project rows) | 5 years | Purged | Trigger exception (DBA-1) |
| `security_events` | **24 months** (proposed, DBA-12; ERD had 5 years) | Purged | Trigger exception |
| `otp_requests` | **30 days** (ERD had 90) | Deleted | Retention job |
| `refresh_tokens` | Expiry + 7 days | Deleted | Retention job |
| `user_action_tokens` | Consumed/expired + 30 days | Deleted | Retention job |
| `user_devices` | Disabled + 30 days, or unseen 180 days | Deleted | Retention job |
| `outbox_messages` + `notification_dispatches` | PROCESSED 30 days; DEAD 90 days | Deleted (CASCADE) | Retention job |
| `notifications` | 12 months | Deleted | Retention job |
| Orphan uploads | 24 h | Object + row deleted | Existing orphan job (+ DBA-14 fix) |
| Infected files | — | Object deleted at once, row kept (forensics) until the project purge | Scan worker |
| Database backups | 30 days daily + 7 days PITR | Expire automatically | Provider |
| Logical export copies (§5) | 90 days | Expire (bucket lifecycle) | Storage lifecycle |
| Application / DB logs | 90 days **[ASSUMPTION]** | Expire | Log bucket retention |

Purged or anonymized data can still exist in backups for up to **30 days** (90 days for the monthly export copies).
The privacy policy must say so (PM, together with P-9).

### 3.2 Project purge procedure (outline for the build phase)
Runs as `platform_retention`, one project per transaction, `SET LOCAL app.retention_purge = 'on'`:
1. Select projects with `closed_at < now() - interval '5 years'` (or drafts per the rule above), `LIMIT 200`.
2. Delete the storage objects of their files first (idempotent; a failure leaves the rows for the next run).
3. Delete in this order: `notifications` (by project/service), `ratings`, `chat_message_attachments`,
   `chat_read_markers`, `chat_messages`, `conversations`, `deliverables`, `delivery_rounds`,
   `info_request_attachments`, `service_info_requests`, `assignment_history`, set `project_services.current_assignment_id
   = NULL`, `service_status_history`, `service_assignments`, `project_references`, `project_spaces`, `project_styles`,
   `audit_log` (project rows), `project_services`, `files`, `projects`.
4. Write one `audit_log` row `PROJECT_PURGED` (entity id + reference only) **after** the purge, as System. This row
   follows the 5-year rule like every other audit row.

Grants for `platform_retention`: `SELECT, DELETE` on the tables above and the technical tables in §3.1; `UPDATE` on
`project_services (current_assignment_id)` and on the personal columns of `users`, `projects`, `consents`, `files`;
nothing else.

---

## 4. KSA data residency checklist (NFR-14, architecture §8)

| # | Item | Requirement | How to verify (DevOps / DBA) |
|---|---|---|---|
| R-1 | Primary database | Managed PostgreSQL in the chosen **Saudi region** (Q-1) | Instance region in the console/IaC |
| R-2 | HA standby | Same Saudi region, another zone | Instance config |
| R-3 | Read replicas (none in Phase 1) | If added later: Saudi region only | IaC review |
| R-4 | Automated backups | Backup location **explicitly set** to the Saudi region. Some providers default to a multi-region location, so the default is not enough | Backup settings / `gcloud sql instances describe` (or equivalent) |
| R-5 | PITR / WAL archive | Same region as the backups | Provider docs + settings |
| R-6 | Logical export copies (§5) | Bucket in a Saudi region, separate account/project, encrypted with a KSA KMS key | Bucket location + policy |
| R-7 | Encryption keys | Storage encryption with a customer-managed key (CMEK) in the KSA KMS **[recommended]**; TLS 1.2+ for every connection (`sslmode=verify-full`) | KMS key location; `ssl` / `require_secure_transport` settings |
| R-8 | Database logs | PostgreSQL logs, slow-query logs, audit logs (pgaudit) and query insights stored in a **Saudi-region log bucket**; no global default sink | Log router / bucket location |
| R-9 | Personal data in logs | `log_parameter_max_length = 0` and `log_parameter_max_length_on_error = 0` (no bind values in logs); no SQL text with parameters sent to Sentry/APM (EF Core `EnableSensitiveDataLogging` **off** in production) | Parameter check; code review |
| R-10 | Monitoring / metrics | Metrics without data values may leave the region only if Q-2 allows it; `pg_stat_statements` texts are normalized (no literals) | Q-2 decision |
| R-11 | Restore-test instances | Created in the Saudi region and destroyed after the test | Restore test record (§5.4) |
| R-12 | Non-production environments | Dev/staging use **synthetic data**. Production copies only inside KSA, masked, with the PO's approval | Environment policy |
| R-13 | People access | No production dumps on laptops. DBA/support access through a KSA bastion or the provider console with MFA. Provider support access outside KSA is covered by the contract | Access review (quarterly) |
| R-14 | Hangfire / Redis | Hangfire lives in the same database. Redis (cache, rate limits, SignalR backplane) is in the Saudi region with no persistence of personal data | IaC |
| R-15 | Cross-border flows (Google/Apple sign-in, FCM, email) | Not database data; follow the Q-2 decision. Push payloads carry ids only (architecture §7) | Q-2 |

---

## 5. Backup, PITR and restore tests (NFR-08)

### 5.1 Approach
| Layer | What | Schedule | Retention | Where |
|---|---|---|---|---|
| Automated backup | Provider snapshot/full backup of the instance | Daily, 01:00 Asia/Riyadh | **30 days** (NFR-08) | Saudi region (R-4) |
| PITR | Continuous WAL archiving | Continuous | **7 days** (architecture §8 minimum; 14 days if the cost is negligible) | Saudi region |
| Logical export | `pg_dump -Fc` of the database (schemas `app`, `hangfire`) + `pg_dumpall --roles-only` (no passwords), using the provider's export to bucket | Monthly, after the restore test | 90 days, bucket with retention lock (protects against deletion or ransomware) | Separate KSA account/project (R-6) |
| HA | Synchronous standby in another zone | Continuous | — | Same region |
| Files | Object versioning; noncurrent versions expire after 30 days | Continuous | 30 days | Same bucket region |

The database and the files are restored to the **same point in time**. A PITR to time T keeps the object versions of T,
because noncurrent versions are kept 30 days ≥ the PITR window. The orphan job must not run on a restored environment
until a reconciliation check passes: every `files.storage_key` with `storage_deleted_at IS NULL` must exist in the bucket.

### 5.2 RPO / RTO proposal
| Scenario | RPO | RTO | How |
|---|---|---|---|
| Zone or instance failure | **0** (sync standby) | **≤ 5 min** | Automatic HA failover; Npgsql reconnects |
| Human error / bad migration / corruption | **≤ 5 min** (WAL) | **≤ 4 h** (expected < 1 h in year 1 at ≈ 3 GB) | PITR to a new instance, point the app at it (or copy the lost rows back) |
| Loss of the provider's Saudi region | **≤ 24 h** (daily copy) / ≤ 30 days (monthly export only) | **≤ 48 h** | Rebuild from the latest export in a second KSA location **[DECISION NEEDED with Q-1]**: some providers have only one Saudi region |

These targets fit 99.5 % monthly availability (≈ 3.6 h allowed downtime/month).

### 5.3 Monthly restore test (procedure)
1. Pick a target time T (random, within the last 7 days). Record the latest row times at T from monitoring.
2. PITR-restore production to a **new instance in the Saudi region** (R-11), with no public IP and the network
   restricted to the DBA bastion.
3. Checks:
   - `SELECT max(occurred_at) FROM app.service_status_history;` and the same on `chat_messages` and `audit_log`: within
     5 min of T (**RPO met**).
   - Row counts of the main tables against the production counts at T (± expected).
   - Append-only triggers and grants exist (`SELECT tgname FROM pg_trigger WHERE NOT tgisinternal`; role privileges
     via `information_schema.role_table_grants`).
   - `amcheck`: `bt_index_check` on the PKs of the 5 largest tables.
   - An API smoke test in read-only mode against the restored instance (sign-in with a test admin, open a project
     timeline).
4. Measure the time from the restore request to "checks passed" (**RTO**).
5. Every quarter, also restore the latest **logical export** into an empty instance (proves the out-of-provider copy),
   and restore one deleted file version from the bucket.
6. Destroy the instance. Record the result in `docs/dba/backup-restore.md` (date, T, RPO achieved, RTO achieved,
   issues, operator).

**Last result:** not run yet. No environment exists (design phase). The first test is due before go-live, on staging
with the 5-year generated dataset (DBA-21), and then monthly in production.

---

## 6. Managed PostgreSQL requirements for the cloud choice (answer to ERD P-12, input to Q-1)

| Area | Requirement | Mandatory? |
|---|---|---|
| Region | Saudi region for the instance, HA standby, backups, PITR and logs (§4) | **Yes** |
| Version | **PostgreSQL 17** (EOL Nov 2029); 16 is the minimum acceptable. Plan one in-place major upgrade during the 5 years. The design needs ≥ 15 (`NULLS NOT DISTINCT`) | **Yes (≥ 16)** |
| HA | Zone-redundant synchronous standby, automatic failover | **Yes** (99.5 %) |
| Backups | Daily automated, 30-day retention, PITR ≥ 7 days, backup location selectable | **Yes** |
| Export | `pg_dump`/export to object storage in the same country | **Yes** |
| Encoding/locale | `UTF8` with a UTF-8 LC_CTYPE (`en_US.UTF-8` or `C.UTF-8`) at database creation (DBA-5) | **Yes** |
| Extensions | `pg_trgm` (search, FR-65) | **Yes** |
| | `pg_stat_statements` (tuning) | **Yes** |
| | `amcheck` (restore tests) | Recommended |
| | `pgaudit` (DDL and role changes, admin sessions) | Recommended |
| | `auto_explain` (plans of slow queries) | Recommended |
| | Not needed: `uuid-ossp`, `pgcrypto`, `pg_partman`, `pg_cron`, `postgis` | — |
| Roles | Ability to create login and NOLOGIN roles, `ALTER ROLE ... SET`, `ALTER DEFAULT PRIVILEGES`, triggers and plpgsql functions with the admin user (not superuser) | **Yes** |
| Security | TLS enforced, private networking (no public IP), customer-managed keys (CMEK), IAM/MFA on the console, audit log of admin actions | **Yes** (CMEK recommended) |
| Size (year 1) | 2 vCPU / 8 GB RAM, 50 GB SSD with auto-grow, HA. Review at 70 % CPU or 3 GB working set; ≈ 4 vCPU / 16 GB expected around year 3 | — |
| Connections | `max_connections` ≈ 200. Npgsql pools: API `Max Pool Size=30` × up to 4 instances, Worker 20, Hangfire 10. No PgBouncer in Phase 1 | — |

**Parameters** (where the provider allows them):
```
timezone = 'UTC'
shared_preload_libraries = 'pg_stat_statements,auto_explain,pgaudit'
pg_stat_statements.track = top
track_io_timing = on
log_min_duration_statement = 500ms
log_parameter_max_length = 0
log_parameter_max_length_on_error = 0
log_lock_waits = on
log_temp_files = 10MB
log_autovacuum_min_duration = 10s
auto_explain.log_min_duration = 2s
auto_explain.log_analyze = off
idle_in_transaction_session_timeout = 60s     -- server-wide safety net; roles override (DBA-16)
random_page_cost = 1.1                         -- SSD
default_toast_compression = lz4
wal_compression = zstd
pgaudit.log = 'ddl,role'
```
`EFCore.NamingConventions` for EF Core 10 (the other half of P-12) is a build-time check for the backend developer.
If no EF Core 10 build exists, use explicit `ToTable`/`HasColumnName`; it makes no difference to the database.

---

## 7. Summary of findings

| # | Severity | Object | Finding | Proposed fix | Resolution (backend developer) |
|---|---|---|---|---|---|
| DBA-1 | **Major** | `tg_append_only`, immutability triggers, RESTRICT FKs | 5-year purge impossible | Guarded retention exception (role + session flag + age per trigger args); purge procedure; ratings decision **[PO]** | |
| DBA-2 | **Major** | Roles script §3.1 | Default privileges don't apply (migrator owns objects); no sequence grants; Hangfire needs CREATE | `ALTER ROLE platform_migrator SET role = platform_owner`; schemas created by admin; sequence grants; Hangfire schema installed by migrator; CI owner check | |
| DBA-3 | **Major** | 13 FK columns | No index for FK checks on delete/purge | Add the listed (partial) indexes; full `refresh_tokens(user_id)` index | |
| DBA-4 | **Major** | `outbox_messages` | PROCESSING rows lost after a worker crash | Use `next_attempt_at` as lease; include PROCESSING in the due index/poll; drop `locked_until` | |
| DBA-5 | **Major** | DB locale, trigram indexes, `name_ar` uniques | Arabic not indexed under C ctype; no Arabic normalization | UTF-8 LC_CTYPE at creation; `app.normalize_search()` + generated `*_search` columns with trigram indexes | |
| DBA-6 | **Major** | Denormalized `project_id`/`project_service_id` | Copies not checked; DA-02 access relies on them | Composite FKs + supporting unique constraints | |
| DBA-7 | Minor | `project_services.last_client_reminder_at`, `users.last_sign_in_at` | Bookkeeping updates change `xmin` → spurious 409 | Move reminder markers to `service_reminders` | |
| DBA-8 | Minor | History tables | Same `occurred_at` within a transaction; v7 not monotonic | `seq bigint GENERATED ALWAYS AS IDENTITY`; order by `seq` | |
| DBA-9 | Minor | 6 indexes | Redundant / low value | Drop or make partial as listed | |
| DBA-10 | Minor | Purged tables | No time index for purges | BRIN / btree as listed; batched deletes | |
| DBA-11 | Minor | `trg_deliverables_frozen`, BR-01/BR-03 triggers | INSERT not covered; write-skew race | Add INSERT; lock parent row in constraint triggers | |
| DBA-12 | Minor | `security_events`, `otp_requests` | Retention longer than needed for personal data | 24 months / 30 days **[PDPL counsel]** | |
| DBA-13 | Minor | `notifications.params` | Deleted user's name stays in others' inboxes | Store ids, resolve names at read time (or accept + privacy policy) | |
| DBA-14 | Minor | Tokens, devices, DEAD outbox, drafts, draft files, Hangfire | No retention rule; files of deleted drafts never cleaned | Rules in §3.1; mark draft files for deletion | |
| DBA-15 | Minor | Various CHECKs, `uq_role_grants__active` | Missing positive checks; outbox code regex contradiction; magic UUID | Add CHECKs; fix regex; `NULLS NOT DISTINCT` | |
| DBA-16 | Minor | Roles | No timeouts/limits; read-only role sees contact data | Per-role settings; masked views for `platform_readonly` | |
| DBA-17 | Minor | Hot/queue tables | Default fillfactor/autovacuum | Storage parameters as listed | |
| DBA-18 | Info | `uq_project_services__project_catalog` | ER-4 partial unique | Confirmed as proposed | |
| DBA-19 | Info | UUIDv7, P-10, P-14, audit FKs, types, view, xmin | Confirmations | Document the audit-FK index exception in §0 | |
| DBA-20 | Info | All | Partitioning | Not needed in Phase 1; revisit thresholds given | |
| DBA-21 | Info | P-15 | Index validation | 5-year dataset + EXPLAIN plan in build phase | |

## 8. Open questions and assumptions
- **[PO / PDPL counsel]** "Kept 5 years" = purge 5 years after project closure (§3.1); security events 24 months; OTP
  30 days; drafts purged after 12 months; whether ratings survive a project purge.
- **[Q-1]** Cloud provider: decides whether a second Saudi location exists for region-loss recovery (§5.2) and whether
  CMEK, pgaudit and backup location selection are available (§6).
- **[ASSUMPTION]** Growth +30 %/year after year 1; average file 5 MB; 1,000 daily active users in year 1 (§2).
- **[TL]** DBA-15 self-transition CHECK; DBA-7 choice (side table vs accept).
