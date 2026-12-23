# DBA review: M2 first migration as applied on `dsr_dev` (2026-12-18)

Scope: migration `20261218000000_InitialSchema` on PostgreSQL 17 (`dsr_dev`, schema `app`) against ERD v1.1 and DBA-1..21
(`dba-review.md` §7). Method: read-only catalog queries through the new `DbTool -- inspect` command (30 queries, run
in a READ ONLY transaction as `dsr_migrator`; no `psql`). Full raw output: `inspect-2026-12-18.txt` (same folder).
Source reviewed: `src/api/src/Platform.Persistence/Sql/01..04*.sql`, `src/api/docs/database-setup.md`.

## Verdict

**Approved with one Major fix.** Ownership, grants, append-only triggers, FK indexes, composite FKs, the ER-4 index and
the outbox lease match the ERD. One Major defect (`normalize_search` deletes Arabic-Indic digits) must be fixed before
B1 stores real data, because it lives in stored generated columns. The rest are Minor/Info. No Blocking findings.

## Findings

| # | Severity | Object | Finding | Fix |
|---|---|---|---|---|
| M2-1 | **Major** | `app.normalize_search()`, `projects.title_search`, `users.full_name_search`, `uq_*__name_ar` | The tashkeel range in the regexp (U+064B–U+0670, copied from ERD §3.8) also contains the Arabic-Indic digits U+0660–U+0669 and the punctuation U+066A–U+066F. Proof: `normalize_search('٢٠ Abc  X')` returns `' abc  x'` (Q14). A title such as "فيلا ٢٠٢٥" is indexed as "فيلا", and searching for digits finds nothing. | Strip only the tashkeel: pattern `[ً-ٰٟ]`. Also map the digits U+0660–0669 and U+06F0–06F9 to `0-9` (Western digits are the project default). Keep tatweel (U+0640) **last** in the `translate` source, so it is the one character without a target and is deleted: `lower(regexp_replace(translate(t, 'أإآٱىة' \|\| '٠١٢٣٤٥٦٧٨٩' \|\| '۰۱۲۳۴۵۶۷۸۹' \|\| 'ـ', 'اااايه' \|\| '0123456789' \|\| '0123456789'), '[ً-ٰٟ]', '', 'g'))` (27 source characters, 26 target characters). Add to the `04_seed.sql` acceptance test: `normalize_search('٢٠٢٥') = '2025'` and `normalize_search('محمّد') = 'محمد'`. Because the migration is not released, edit the initial migration and reset `dsr_dev`; after the first release this needs a migration that rebuilds the two generated columns and indexes. Update ERD §3.8 and the C# `SearchText.Normalize` with the same rule. |
| M2-2 | Minor | `app.retention_delete_allowed`, `purge_project` | The trigger compares each row's own time with the policy period, but `purge_project` selects projects by `closed_at`. Rows written after closure (the rating of the last service, late chat, a later admin audit row) are younger than `closed_at + 5 years`, so the purge raises 42501 and rolls back until the youngest row is also 5 years old. It fails safe and recovers by itself, so it only delays a purge. | Select purge candidates with a margin (`closed_at < now() - retain_for - interval '30 days'`) in the retention job, or have the trigger exception also accept "the row's project is purgeable". Add an integration test: purge a project that has a rating created after `closed_at`. |
| M2-3 | Minor | `retention_delete_allowed` | `pg_has_role(session_user, 'dsr_retention', 'MEMBER')` is also true for roles that are members without inheriting or `SET` (the dev admin `claudelocal_admin` holds `dsr_retention` with ADMIN OPTION only, Q4). It is harmless here (it has no DELETE privilege), but `USAGE` expresses "may use the role's privileges". | Use `'USAGE'` instead of `'MEMBER'`. In production, drop the provisioning admin's memberships after setup (`REVOKE dsr_retention, dsr_app, dsr_migrator FROM <admin>`). |
| M2-4 | Minor | Functions in `app` | `EXECUTE` is still granted to PUBLIC on every function (Q7), including `purge_project` and the `tg_*` functions. The default ACL adds `dsr_app` and `dsr_retention` but does not remove PUBLIC. `purge_project` is SECURITY INVOKER, so `dsr_app` cannot damage anything (the purge aborts on the first protected delete), but the surface is larger than needed. | In `01_...sql`: `ALTER DEFAULT PRIVILEGES FOR ROLE dsr_owner IN SCHEMA app REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;` plus `REVOKE EXECUTE ON ALL FUNCTIONS IN SCHEMA app FROM PUBLIC;` and grant EXECUTE on `app.normalize_search` to `dsr_app` (the generated columns need it). |
| M2-5 | Minor | `dsr_retention` role settings | Only `statement_timeout = 5min` is set. No `lock_timeout` or `idle_in_transaction_session_timeout` (DBA-16 asked for per-role limits). | `ALTER ROLE dsr_retention SET lock_timeout = '10s'; ALTER ROLE dsr_retention SET idle_in_transaction_session_timeout = '2min';` in `DbTool setup` and `00-roles-and-database.sql`. |
| M2-6 | Minor | `DbTool smoke` clean-up | See "Test clean-up" below: acceptable in dev/test with two guards that are missing now. | Add the guards listed there. |
| M2-7 | Info | Database locale | `dsr_dev`: UTF8, provider ICU, `datlocale = und`, `datcollate = datctype = en-US` (Windows libc defaults). `pg_trgm` works on Arabic (acceptance test passes, Q14/Q15). ICU `und` is the root collation: Arabic sorts by code point order, not by a culture-aware order. | Production checklist: Linux with `LC_CTYPE` set to a UTF-8 locale (`C.UTF-8` or `en_US.UTF-8`, never `C`), and the same `show_trgm` acceptance test. For Arabic `ORDER BY name_ar` consider ICU locale `ar` on the lookup name columns (a per-column collation) when the first admin list is built. |
| M2-8 | Info | `retention_policies.updated_by` | The only FK without an index (Q17). Table has 15 rows. | None (DBA-19 exception, same as the audit FKs). |
| M2-9 | Info | `verify` command | `verify` checks table count, owner, Arabic trigram and the append-only UPDATE, but not trigger state or grants. | Add: all protection triggers `tgenabled = 'O'`, and `dsr_app` has no UPDATE/DELETE/TRUNCATE on the 4 history tables (Q5/Q11). Run it in the production health report as well. |

## Status of the Minor findings (2026-12-19, B1 M1 t3)

M2-2, M2-3, M2-4: migration `20261219020000_AccountSelfService` (purge margin of 30 days, `USAGE`, EXECUTE revoked from
PUBLIC; `dsr_app` and `dsr_retention` keep theirs). M2-5: `ALTER ROLE` in `DbTool setup`, `db/00-roles-and-database.sql`
and applied to the `dsr_dev` cluster. Not done here: the M2-2 integration test (purge with a rating newer than `closed_at`,
needs the retention job), M2-6, M2-9. M2-1 is not part of t3.

## What was checked (all against the live `dsr_dev`)

| Check | Result | Query |
|---|---|---|
| Ownership | Database, schemas `app` and `hangfire`, all tables, sequences and functions owned by `dsr_owner`; 0 objects owned by another role. `dsr_owner` is NOLOGIN; `dsr_migrator` has `role = dsr_owner` and `lock_timeout = 5s`. | Q1–Q4 |
| `dsr_app` on history tables | `service_status_history`, `assignment_history`, `audit_log`, `security_events`: exactly `INSERT, SELECT`. `retention_policies`: `SELECT`. Every other table: `DELETE, INSERT, SELECT, UPDATE`. No `TRUNCATE`, `TRIGGER` or `REFERENCES`. No access to `__ef_migrations_history`. | Q5, Q6, Q6b |
| `dsr_retention` | `SELECT` on every table; `DELETE` on the purgeable tables; `INSERT` on `audit_log`, `security_events`; column `UPDATE` only on the anonymization columns of `users`, `projects`, `consents`, `files`, `project_services`. No `DELETE` on `users`. | Q8, Q9 |
| Role limits | `dsr_app`: 120 connections, `statement_timeout 15s`, `idle_in_transaction 30s`, `lock_timeout 5s`; no role has SUPERUSER, CREATEDB, CREATEROLE or BYPASSRLS. | Q3 |
| Default privileges | Tables `arwd` and sequences `rU` for `dsr_app`; functions `X` for `dsr_app`, `dsr_retention`. Sequence grants present. | Q10, Q27 |
| Append-only triggers | 4 row triggers (`tgtype 27` = BEFORE UPDATE OR DELETE) and 4 TRUNCATE statement triggers (`34`) on the 4 history tables, all enabled. Exception `retention_delete_allowed` needs DELETE + membership of `dsr_retention` + `app.retention_purge = 'on'` + row older than the policy; a missing policy refuses (fail closed). Policy keys exist (`PROJECT_CLOSED` 5y, `AUDIT_LOG` 5y, `SECURITY_EVENTS` 2y). Also present and enabled: chat, ratings, deliverables, catalog and lookup guards, BR-01 and BR-03 as deferrable initially-deferred constraint triggers. | Q11, Q12, Q29 |
| `normalize_search` | `IMMUTABLE PARALLEL SAFE`, owned by `dsr_owner`. Alef forms, ى, ة, tatweel, tashkeel and case work (`إسلامـي`→`اسلامي`, `مدرسة`→`مدرسه`, `مُحَمَّد`→`محمد`). **Digits are deleted (M2-1).** | Q13, Q14 |
| Trigram indexes | `ix_projects__title_search_trgm`, `ix_users__full_name_search_trgm` (GIN, `gin_trgm_ops`) on generated `STORED` columns; 4 `uq_*__name_ar` unique indexes on `normalize_search(name_ar)`. `pg_trgm 1.6`. | Q15, Q16, Q28 |
| FK indexes (DBA-3) | 94 FKs. 40 have no full index starting with the FK columns: most are covered by a partial `... IS NOT NULL` index (usable for `col = $1`); the composite ones have an index on the leading column (`ix_ah__service_seq`, `ix_ah__assignment`, `ix_ssh__service_seq`, `ix_deliverables__round`, `uq_ratings__service`, `ix_service_assignments__service`, `ix_project_services__current_assignment`, `ix_project_services__linked_design`), checked in the SQL; only `retention_policies.updated_by` has none (M2-8). | Q17 |
| Composite FKs (DBA-6) | 8 composite FKs, all present: `(project_service_id, project_id)` on `service_assignments`, `service_status_history`, `assignment_history`, `ratings`; `deliverables → delivery_rounds`; `current_assignment (id, project_service_id, freelancer_id)`; `linked_design (id, project_id, service_type)` through the generated `linked_design_type` (P-10 works on PG 17). | Q16, Q19 |
| ER-4 | `uq_project_services__project_catalog` is unique `(project_id, catalog_service_id) WHERE status <> 'CANCELLED'`. | Q20 |
| Outbox lease (DBA-4) | No `locked_until` column; `ix_outbox_messages__due (next_attempt_at) WHERE status IN ('PENDING','FAILED','PROCESSING')` and the same pattern with `SENDING` on `notification_dispatches`; `DEAD` and `PROCESSED` partial indexes for the purge. | Q20, Q21 |
| Locale | UTF8, ICU `und` (see M2-7). No column carries an explicit collation. | Q22, Q23 |
| Hygiene | 49 tables + EF history; every table has a PK; no `timestamp without time zone`, no float columns; no invalid indexes, no unvalidated constraints, no duplicate indexes; no SECURITY DEFINER function; schema `hangfire` empty with default privileges. | Q24–Q26, Q12, Q30 |

## Test clean-up that disables the append-only trigger

`DbTool smoke` runs, as `dsr_migrator` (`SET role = dsr_owner`), inside one transaction:
`ALTER TABLE app.security_events DISABLE TRIGGER trg_security_events_append_only; DELETE ...; ENABLE TRIGGER ...`.

**Acceptable for dev and test**, because: only the table owner can do it (`dsr_app` and `dsr_retention` cannot, Q5, Q8);
the DDL is transactional, so a crash or error rolls back to "enabled" (the trigger is `O` = enabled when inspected,
Q11); it only touches the smoke user's rows; and the alternative (leaving smoke users and their security events) pollutes
`dsr_dev`. The cost is a `SHARE ROW EXCLUSIVE` lock on `security_events` for the length of the transaction, which blocks
the API's sign-in events briefly (the 5 s `lock_timeout` bounds it).

Required guards (add to `smoke`, M2-6):
1. Refuse unless the database name ends with `_dev` or `_test` and the host is `localhost`.
2. Never call it from the API, the Worker or a deployment script; the migrator credential must not exist on production
   application servers. In production the owner can still disable triggers, so add a check to the daily health report
   that all protection triggers have `tgenabled = 'O'` (M2-9) and enable DDL logging (`log_statement = 'ddl'` or pgaudit).

## Queries used

All 30 queries are in `DbTool -- inspect` (`tools/Platform.DbTool/Program.cs`, method `InspectAsync`); run it with
`dotnet run --project src/api/tools/Platform.DbTool -- inspect`. It is read-only (`SET TRANSACTION READ ONLY`), needs only
the Migrator connection string from user-secrets, and prints no secrets.
