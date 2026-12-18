<!-- Part 2 of 2 of dba-review.md (database/dba-review.md). Contents: ../dba-review.md -->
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
| DBA-1 | **Major** | `tg_append_only`, immutability triggers, RESTRICT FKs | 5-year purge impossible | Guarded retention exception (role + session flag + age per trigger args); purge procedure; ratings decision **[PO]** | **Resolved** (erd §3.1, §3.6, §2.13). Periods read from `retention_policies`, not trigger args. Ratings purged with their project (TL); PO question P-17 |
| DBA-2 | **Major** | Roles script §3.1 | Default privileges don't apply (migrator owns objects); no sequence grants; Hangfire needs CREATE | `ALTER ROLE platform_migrator SET role = platform_owner`; schemas created by admin; sequence grants; Hangfire schema installed by migrator; CI owner check | **Resolved** (erd §0, §3.1 a–f) |
| DBA-3 | **Major** | 13 FK columns | No index for FK checks on delete/purge | Add the listed (partial) indexes; full `refresh_tokens(user_id)` index | **Resolved** (erd §2.1, §2.4–§2.11; rule in §0) |
| DBA-4 | **Major** | `outbox_messages` | PROCESSING rows lost after a worker crash | Use `next_attempt_at` as lease; include PROCESSING in the due index/poll; drop `locked_until` | **Resolved** (erd §2.11, §3.7); same pattern on `notification_dispatches` (`SENDING`) |
| DBA-5 | **Major** | DB locale, trigram indexes, `name_ar` uniques | Arabic not indexed under C ctype; no Arabic normalization | UTF-8 LC_CTYPE at creation; `app.normalize_search()` + generated `*_search` columns with trigram indexes | **Resolved** (erd §0, §2.1, §2.3, §2.4, §3.8). The DBA's `translate()` mapped `ة` to itself; the ERD maps it to `ه` as intended |
| DBA-6 | **Major** | Denormalized `project_id`/`project_service_id` | Copies not checked; DA-02 access relies on them | Composite FKs + supporting unique constraints | **Resolved** (erd §2.4–§2.10, §3.9); `current_freelancer_id` included via a 3-column unique |
| DBA-7 | Minor | `project_services.last_client_reminder_at`, `users.last_sign_in_at` | Bookkeeping updates change `xmin` → spurious 409 | Move reminder markers to `service_reminders` | **Resolved** (erd §2.4, §2.5) for the reminder. **Accepted** for `users.last_sign_in_at`: it is updated at most once per sign-in, and an admin edit of a user colliding with it is rare and gives a retryable 409; keeping it avoids a second table and a join on the user list |
| DBA-8 | Minor | History tables | Same `occurred_at` within a transaction; v7 not monotonic | `seq bigint GENERATED ALWAYS AS IDENTITY`; order by `seq` | **Resolved** (erd §2.5, §2.6, §2.12) |
| DBA-9 | Minor | 6 indexes | Redundant / low value | Drop or make partial as listed | **Resolved** (erd §2.1, §2.4, §2.6, §2.8). `ix_freelancer_work_roles__role` kept (harmless, as the DBA said) |
| DBA-10 | Minor | Purged tables | No time index for purges | BRIN / btree as listed; batched deletes | **Resolved** (erd §2.1, §2.11, §3.6) |
| DBA-11 | Minor | `trg_deliverables_frozen`, BR-01/BR-03 triggers | INSERT not covered; write-skew race | Add INSERT; lock parent row in constraint triggers | **Resolved** (erd §2.1, §2.2, §2.7, §3.1); `ix_project_services__catalog` kept |
| DBA-12 | Minor | `security_events`, `otp_requests` | Retention longer than needed for personal data | 24 months / 30 days **[PDPL counsel]** | **Resolved** (erd §2.13 seed, §3.6) as configuration; values stay `confirmed = false` until counsel confirms (P-8) |
| DBA-13 | Minor | `notifications.params` | Deleted user's name stays in others' inboxes | Store ids, resolve names at read time (or accept + privacy policy) | **Resolved** (erd §2.11): `params` holds ids only. Free text in history stays accepted (P-9) |
| DBA-14 | Minor | Tokens, devices, DEAD outbox, drafts, draft files, Hangfire | No retention rule; files of deleted drafts never cleaned | Rules in §3.1; mark draft files for deletion | **Resolved** (erd §2.4 `draft_purge_notices`, §2.8 `files.delete_requested_at`, §2.13, §3.6); draft period pending PO (P-8) |
| DBA-15 | Minor | Various CHECKs, `uq_role_grants__active` | Missing positive checks; outbox code regex contradiction; magic UUID | Add CHECKs; fix regex; `NULLS NOT DISTINCT` | **Resolved** (several tables, §2). **Accepted:** the optional self-transition CHECK on `from_status`/`to_status` is not added: the TL has not confirmed that a self-transition is never legal, and the transition table in code already rejects it (open point P-18) |
| DBA-16 | Minor | Roles | No timeouts/limits; read-only role sees contact data | Per-role settings; masked views for `platform_readonly` | **Resolved** (erd §3.1 a, c) |
| DBA-17 | Minor | Hot/queue tables | Default fillfactor/autovacuum | Storage parameters as listed | **Resolved** (erd §3.1 d) |
| DBA-18 | Info | `uq_project_services__project_catalog` | ER-4 partial unique | Confirmed as proposed | **Resolved** (erd §2.4, change log ER-4 / DBA-18) |
| DBA-19 | Info | UUIDv7, P-10, P-14, audit FKs, types, view, xmin | Confirmations | Document the audit-FK index exception in §0 | **Resolved** (erd §0 "FK indexes"); P-10 proof stays in the first migration |
| DBA-20 | Info | All | Partitioning | Not needed in Phase 1; revisit thresholds given | **Accepted:** no partitioning in Phase 1 (largest table < 5 GB in 5 years); revisit at 50 GB / 100 M rows or a purge batch over 30 min (erd §3.6 alert, §6) |
| DBA-21 | Info | P-15 | Index validation | 5-year dataset + EXPLAIN plan in build phase | **Accepted:** a build-phase task, not a design change (erd §6 P-15; results go to `docs/dba/tuning.md`) |

## 8. Open questions and assumptions
- **[PO / PDPL counsel]** "Kept 5 years" = purge 5 years after project closure (§3.1); security events 24 months; OTP
  30 days; drafts purged after 12 months; whether ratings survive a project purge.
- **[Q-1]** Cloud provider: decides whether a second Saudi location exists for region-loss recovery (§5.2) and whether
  CMEK, pgaudit and backup location selection are available (§6).
- **[ASSUMPTION]** Growth +30 %/year after year 1; average file 5 MB; 1,000 daily active users in year 1 (§2).
- **[TL]** DBA-15 self-transition CHECK; DBA-7 choice (side table vs accept).
