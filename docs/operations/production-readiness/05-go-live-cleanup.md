# 05 – Go-live cleanup of the `qa-*` data

Owner: DBA (task p8 M5 t4). Files: `infra/db/go-live-cleanup.sql` (one transaction), `scripts/go-live-cleanup.ps1` (wrapper).
Run it **once, on production, before real users exist** (and on a copy first).

## 1. Where it fits
In the deploy runbook (`02-deploy-rollback-runbook.md`) and the database go-live steps (`04-database-go-live.md`): after the migrations and
seed data are in place, **before** the system is opened to real users and with the API and Worker stopped:
1. Back up (`04-database-go-live.md` §3 / cloud snapshot). 2. `-DryRun` and read the counts. 3. Real run with `-BackupTaken`.
4. Delete the listed uploaded files from the storage. 5. Start API + Worker, run the smoke test (`scripts/smoke.ps1`).

## 2. How to run
```
pwsh scripts/go-live-cleanup.ps1 -Database <db> -DryRun                       # counts only, ROLLBACK
pwsh scripts/go-live-cleanup.ps1 -Database <db> -BackupTaken                  # real run, COMMIT
pwsh scripts/go-live-cleanup.ps1 -Database <db> -BackupTaken -UploadsRoot <dir> -DeleteFiles   # also deletes files on disk
```
- Connects as the environment's migrator with `SET ROLE dsr_owner` (it owns the tables and may disable the guard triggers); the password is read
  from the user-secrets and passed to `psql` through `PGPASSWORD` only. No secret is stored in a file. In the cloud run `infra/db/go-live-cleanup.sql`
  with `psql -v dry_run=1|0 -v keys_file=<path> -f ...` as the owner role.
- The live staging database is refused for a real run unless `-AllowLive`. A real run without `-BackupTaken` is refused.
- Any error rolls the whole transaction back (nothing changes). The script stops before deleting when real and QA data are mixed (pre-flight)
  and after the delete if any QA row is still found (post-check).
- Uploaded files: the keys are written to `-KeysFile` (default in the temp folder). With `-UploadsRoot` they are matched to files on disk and
  `-DeleteFiles` removes them; for cloud object storage delete the keys with the provider's tool.
- Optional `-NoCounterReset`: by default, when no project is left, the reference counter restarts so the first real project is `PRJ-<year>-000001`.

## 3. What counts as QA data
| Kind | Rule |
|---|---|
| Users | e-mail starting `qa-` (covers `qa-smoke-`, `qa-p3m1-`, `qa-p3m6/m7-`, `qa-p5*`, `qa-p6*`, `qa-p7m6/m7-`, `qa-p8m3/m4-`), `perf-`, or `m3-verify-client@` / `m5-verify-client@`; full name starting `QA `/`qa-`/`perf-` (mobile-only test users have no e-mail); **every anonymized (deleted) account** |
| Projects | every project of those users, or whose title starts with `qa`/`perf` |
| Catalog | services named `QA ...` (English) or starting with the Arabic word for "test"; lookup rows with code `QA_*` (cities, styles, property/space types). **Not** `QATIF` (a real city) |
| Everything they own | services, status + assignment history, assignments, delivery rounds, deliverables, info requests, chat messages/attachments/markers/conversations, ratings, notifications, dispatches and outbox messages, devices, tokens, external logins, preferences, idempotency keys, consents, role grants, freelancer profile/cities/services/work roles/workload/summary, files rows |

Choices (the DBA's; the Tech Lead / client may change them):
- **Audit log:** rows whose actor, project or entity is QA are deleted. Rows of the real admin about real data (catalog edits, lookups) stay.
- **Security events:** QA users' rows and the anonymous ones (failed sign-ins: hash + IP only) are deleted; the real admin's own sign-in events stay.
- **OTP requests:** all deleted (short-lived; also exist for sign-ups that never became a user).
- **Consents** of QA accounts are deleted (the "kept with no deletion date" rule is for real users); this needs the guard trigger off, see below.
- **Anonymized accounts** are all treated as QA, valid only because no real user exists yet. If one holds an active ADMIN grant the script stops.
- The reference counter restarts at 0 when no project remains. The real admin account(s) and the 16 catalog services, lookups and retention policies are never touched.

Order (FK-safe): outbox/notifications → chat → ratings → deliverables/rounds → info requests → assignment + status history → references →
services are unlinked (status `CANCELLED`, links cleared, to break the services↔assignments and design→implementation FKs) → assignments →
services → audit → projects → files → freelancer + identity children → users → QA catalog/lookups. The append-only / immutable guard triggers
(audit, history, security events, consents, chat, ratings, deliverables, rounds, info requests, work-role minimum) are disabled **inside the
transaction** with `ALTER TABLE ... DISABLE TRIGGER` and re-enabled before the post-check; a rollback restores them too. The counters/workload
triggers stay on, so the aggregate tables remain correct.

## 4. Trial (2026-12-23, scratch copy of staging)
`scripts/backup-db.ps1 -Environment staging` → `dsr_staging-20261223-134201.dump` (3.7 MB) → `restore-db.ps1` into `dsr_cleanup_trial` (55 tables, 929 users).
`dsr_staging` itself was only read (backup). Two bugs found and fixed during the dry-run (generated column `linked_design_type`; `cancelled_at` check).

| Run | Result |
|---|---|
| Dry run | 5.9 s, rolled back, same counts as below |
| Real run | 5.7 s, committed |
| Second dry run | every selected set = 0 (idempotent); 0.4 s |
| After | guard triggers all enabled (0 disabled); kept: 1 user (`admin@dsr.local`, ADMIN), 0 projects, 16 catalog services, 25 cities, 12 styles, 10 property types, 13 space types, 15 retention policies, 37 audit rows, 979 security events (the admin's), 0 consents |

Selected: 928 users, 354 projects, 481 services, 20 catalog services, 13 lookup rows, 99 files (99 storage keys listed).

Rows deleted per table: notification_dispatches 9,270 · outbox_messages 8,222 · notifications 24,490 · chat_message_attachments 46 · chat_messages 7,211 ·
chat_read_markers 129 · conversations 121 · ratings 19 · deliverables 140 · delivery_rounds 134 · service_info_requests 22 · assignment_history 757 ·
service_status_history 1,510 · project_references 8 · service_assignments 333 · project_services 481 · audit_log 2,931 · projects 354 · files 99 ·
freelancer_services 4,636 · freelancer_cities 374 · freelancer_work_roles 411 · freelancer_profiles 376 · consents 1,740 · refresh_tokens 2,599 ·
user_action_tokens 923 · notification_preferences 11 · idempotency_keys 741 · otp_requests 97 · security_events 2,416 · role_grants 928 · users 928 ·
catalog_services 20 · cities (`QA_*`) 11 · design_styles (`QA_*`) 2 · reference counter reset 1.
(Other tables: 0 rows.) Note `qa-p6m3` and `qa-p7m6` accounts existed too: the `qa-` rule covers them.

The scratch database `dsr_cleanup_trial` was **dropped** afterwards (`restore-db.ps1 -DropTarget`); only `dsr_dev` and `dsr_staging` remain. The upload list was
not matched to disk (staging uploads stay as they are). Staging itself still holds its QA data; run the real cleanup there only if the client wants it.

## 5. Checks after the real run on production
- `-DryRun` again: every `SET` line is 0.
- Sign in as the admin; the admin lists show no projects, one account, the 16 catalog services; the smoke test passes.
- Storage: no object of the key list remains. Cloud logs/monitoring may still contain QA e-mails: clean per provider.
- Files are not deleted by SQL: if the keys list is lost, run the dry run on the backup copy to get it again.
