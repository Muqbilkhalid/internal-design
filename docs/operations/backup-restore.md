# Backup and restore runbook

Owner: DBA (local now) / DevOps (cloud). Written by the Tech Lead in p8 M2 (2026-12-23) from the restore drill in
`docs/database/reviews/2026-12-23-p8-m2.md` §3. Scripts: `scripts/backup-db.ps1`, `scripts/restore-db.ps1`
(details in `docs/operations/environments.md` §5). No passwords are in this document. The scripts read them from
user-secrets and `pgpass.conf`, and the cloud scripts read them from the secret store.

> **Production is the netcup VPS (p10 R1, 2026-12-28).** The VPS backup (encrypted, nightly, off-server to pCloud)
> is in **§9**. Sections 1–7 describe local staging and the earlier cloud proposal; §7 is superseded by §9.

## 1. Targets

| | Local staging (now) | Production (cloud, proposal) |
|---|---|---|
| RPO (data you can lose) | Up to the last manual dump: before every deploy, plus a daily task if one is set up | 15 min (PITR) |
| RTO (time to be back) | Under 15 min. The drill took about 11 s of database work, plus the API restart and checks | 4 h |
| Last drill | 2026-12-23: dump 2.9 s (1.6 MB), restore 7.7 s, all checks equal | Quarterly, after go-live |

## 2. What must be backed up

1. **The database** (`dsr_<env>`, schema `app`, migration history `app.__ef_migrations_history`).
2. **Uploaded files** (deliverables, attachments). Locally they sit in the environment's upload folder on disk. In the cloud they go to the S3-compatible bucket, with versioning on.
   A database restore without the matching files leaves broken links. Back up both at the same time.
3. **Roles (globals)**: `dsr_owner`, `dsr_migrator`, `dsr_app`, `dsr_retention`. A database dump does not hold roles.
   - Locally, `Platform.DbTool` creates the roles.
   - To keep a copy, run `pg_dumpall -h localhost -U claudelocal_admin --globals-only --no-role-passwords`.
   - Passwords are set again from the secret store, never from a file.
4. **The configuration**: the secret names, not their values (`environments.md` §10). Values live in user-secrets and the secret store.

## 3. Local: back up

```powershell
pwsh scripts/backup-db.ps1 -Environment staging      # -> %LOCALAPPDATA%\dsr\staging\backups\dsr_staging-<stamp>.dump
```

The script:
- runs `pg_dump -Fc -Z 6` as the migrator with `--role dsr_owner`
- keeps dumps for 14 days and always keeps the newest 3 (`-KeepDays`, `-KeepMin`)

When to run it:
- **before every deploy or migration** (the deploy runbook requires it)
- optionally every day, with a Windows Task Scheduler task running the same command

The dumps sit on the same server, so copy them somewhere else when the data matters.

## 4. Local: restore drill (monthly, and after any change to the scripts)

Never restore over the live database for a drill. Always use a scratch database.

```powershell
pwsh scripts/backup-db.ps1  -Environment staging
pwsh scripts/restore-db.ps1 -Environment staging -File <dump> -TargetDatabase dsr_restore_drill
# verify (section 6), then:
pwsh scripts/restore-db.ps1 -Environment staging -DropTarget -TargetDatabase dsr_restore_drill
```

`restore-db.ps1` does the following:
- creates the database (UTF-8, ICU `und`, owner `dsr_owner`)
- revokes `PUBLIC`
- grants CONNECT to the app roles
- runs `pg_restore --role=dsr_owner --exit-on-error`
- prints the table count, `catalog_services` and `users`

Record the times and the results in the DBA review or the ops log.

## 5. Local: real recovery (replace staging)

1. Pick the dump: the newest one before the incident. Note its time, because that is your data loss.
2. Restore it into a scratch database first (section 4) and verify it (section 6).
3. Stop the API: `pwsh scripts/deploy-api.ps1 -Environment staging -Stop`. If the Worker runs, stop it too.
4. Back up the broken database first, for later analysis: `backup-db.ps1 -Environment staging`.
5. Replace staging: `pwsh scripts/restore-db.ps1 -Environment staging -File <dump> -TargetDatabase dsr_staging -Force`.
   `-Force` drops the existing database.
6. If the dump is older than the code, run `pwsh scripts/migrate.ps1 -Environment staging`. It must end with `VERIFY OK`.
7. Start the API: `deploy-api.ps1 -Environment staging -StartOnly`. Then run `pwsh scripts/smoke.ps1 -Environment staging`.
8. Restore the upload folder from the same point in time, if it was affected.
9. Drop the scratch database, and write down what happened: the cause, the data-loss window and the time taken.

## 6. Verify a restore

Run these as the admin login with `SET ROLE dsr_owner`, on the source and on the restored database, and compare the results:

```sql
-- tables and total rows, plus a hash of per-table counts
select count(*) from pg_tables where schemaname = 'app';
select md5(string_agg(tablename || '=' || (xpath('/row/c/text()', query_to_xml(
  format('select count(*) c from %I.%I', schemaname, tablename), false, true, '')))[1]::text, ',' order by tablename))
from pg_tables where schemaname = 'app';
-- migrations: count, last id, hash
select count(*), max(migration_id), md5(string_agg(migration_id, ',' order by migration_id)) from app.__ef_migrations_history;
-- owners and grants
select md5(string_agg(c.relname || coalesce(c.relacl::text, '') || pg_get_userbyid(c.relowner), ',' order by c.relname))
from pg_class c join pg_namespace n on n.oid = c.relnamespace where n.nspname = 'app' and c.relkind in ('r','S','v','m');
```

Then:
- run `Platform.DbTool verify` against the restored database
- run a smoke sign-in, if the restored database is the live one

A copy of these queries is in the project workspace under `p8m2\drill-verify.sql`.

## 7. Cloud (when the client picks the provider)

The policy is in `environments.md` §7, and the DBA and the client confirm it once the provider is known. In short:
- **Managed PostgreSQL 17** with automatic backups and **PITR**, kept at least 7 days (14 preferred). PITR is what meets the 15-minute RPO.
- **Snapshots:** a daily snapshot kept 30 days, and a monthly snapshot kept 12 months.
- **Logical dump:** a weekly `pg_dump -Fc`, run with the same script logic, to a separate private bucket in the Saudi region and kept 8 weeks. This protects against losing data at the provider level.
- **Location:** all backups and copies stay in the **Saudi region** (PDPL). Copy across regions only to another Saudi region, if the provider has one, and never abroad.
- **Encryption:** at rest and in transit. Only the ops role can reach the backup buckets.
- **Restore steps:** PITR or a snapshot goes into a **new scratch instance**, never over production. Then:
  1. Verify it (section 6) and run a smoke test.
  2. Switch the API connection strings, or promote the instance.
  3. Run the post-restore steps: grants (`infra/db/fix-grants-p8m2.sql` if the roles were recreated), set the role passwords from the secret store, and restore the bucket versions to the same point in time.
- **Quarterly drill:** restore into a scratch instance, time it, record it, and delete the instance afterwards.
- **Alerts:** a failed or missing backup, a backup older than 26 hours, or storage above 80 %.
- **Production restores and backup setting changes** need an approved release phase and the client.

## 8. Do and don't

- Do: back up before every migration; restore to a scratch database first; record the times.
- Don't:
  - restore over a live database without a fresh backup of it
  - put dumps in the repo or in `docs/`
  - write passwords into scripts or docs
  - run drills against production without the client's approval

## 9. Production VPS (netcup, p10 R1 m3)

Scripts in `infra/vps/`; evidence in `docs/testing/runs/2026-12-29-r1-m3-backups.md`.

### 9.1 What runs

| Item | Setting |
|---|---|
| Nightly backup | `masar-backup.timer`, **00:30 UTC** (03:30 Riyadh), catches up after downtime |
| Before every migration | `deploy.sh` → `/opt/masar/hooks/pre-migrate` → database dump, local only. If it fails, deploy stops before migrating |
| Contents of one backup | `db.dump` (`pg_dump -Fc -Z 6`, taken first), `globals.sql` (roles, no passwords), `uploads.tar` (uploads volume, taken after the dump), `dp-keys.tar` (API Data Protection key ring, volume `masar_dp-keys`, full backups since p10 m4; plain XML inside the encrypted bundle), `manifest.txt` (release, migrations, file counts incl. `dp_key_files`, sha256) |
| Encryption | gpg symmetric AES-256 on the server, passphrase `/etc/masar/backup.key` (root 600, generated on the server). **The client keeps a copy in his password manager**: without it no backup can be restored |
| Local copies | `/opt/masar/backups/masar-<UTC stamp>-<reason>.tar.gpg`, kept 14 days, never fewer than the newest 3 |
| Off-server | rclone to the client's dedicated pCloud account (US), folder `masar-backups`, files older than 30 days deleted; pCloud Rewind stays on. Connected by the client (runbook part 06); until then the backup stays local and logs a WARN |
| Alerts | failure → `masar-alert` (crit) in the journal + `alerts.log`; `masar-healthcheck` WARNs when the last local or off-server backup is older than 26 h |
| Logs | `/var/log/masar/backup.log`; status: `sudo masar-backup --status` |

### 9.2 Targets (VPS)

| | Value |
|---|---|
| RPO | up to 24 h (nightly) + a dump before every migration. PITR/WAL archiving is not set up (one VPS; revisit when data grows) |
| RTO | local restore ~2 s of database work today (§9.4). A new server: ~1 h (bootstrap + harden + restore + DNS), to be measured in the move drill |

### 9.3 Commands

```bash
sudo masar-backup                                   # full backup now (also uploads to pCloud if connected)
sudo masar-backup --status
sudo bash /opt/masar/repo/infra/vps/restore.sh /opt/masar/backups/<file>.tar.gpg --compare-live   # drill
sudo bash /opt/masar/repo/infra/vps/restore.sh pcloud:<file>.tar.gpg --compare-live               # drill from pCloud
```

`restore.sh` only restores into a scratch database named `restore_*`, checks it and drops it (`--keep` keeps it).
A full recovery (replace the live database or set up a new server) is a manual procedure, proven in the
move-to-new-server drill (m3 t5, 2026-12-29). Step by step: `vps-runbook/04-move-server-and-next.md` §1 step 8.
In short:
1. Bootstrap and harden the new server.
2. Copy `.env`, `secrets/` and `/etc/masar/backup.key`.
3. Start only `postgres`. The init script creates the roles; **do not apply `globals.sql`**.
4. Restore: `pg_restore --clean --if-exists`.
5. `infra/db/check-grants.sql` must print an empty line.
6. Unpack the uploads and the Data Protection keys (`dp-keys.tar` → volume `masar_dp-keys`, before the API starts).
7. Deploy the same tag.

`.env`, `secrets/` and `backup.key` must be in the client's password manager too. Without the key no backup can be read.
Keep a second copy of the key (printed, in a safe) and rotate it yearly, keeping the old key for old backups (R3M3-12).

**Restores bring back erased personal data** (DBA R3M3-3): see runbook 04 §1 step 8.8. The privacy policy draft
should say that backups are kept up to 30 days (passed to the lawyer list by the PM).

Grants: `deploy.sh` runs the read-only `infra/db/check-grants.sql` after the migrations and stops the deploy if it
finds a problem. The checks are:
- PUBLIC has rights on schema `public` or on the database
- `dsr_app` can DELETE `app.cities`
- the default privileges give `dsr_app` more than SELECT
- the `dsr_app` connection limit is not between 1 and 60

`masar-healthcheck` runs the same check every 5 minutes as a WARN. Since p10 m4 the grants are set by the EF migration
`20261231010000_ProductionGrants` during the normal `migrate` (no manual step on a new server; Down is a no-op, so a
rollback never loosens them). `infra/db/fix-grants-p8m2.sql` stays as the manual repair for drift. The connection
limit is not in the migration (it needs CREATEROLE): the VPS init script sets it.

### 9.4 Drill results

| Date | Source | Size | Decrypt | pg_restore | Checks | Total | Result |
|---|---|---|---|---|---|---|---|
| 2026-12-29 | local, full (`m3-drill`) | 284 KB | 0.2 s | 0.7 s | 0.4 s | 1.6 s | identical to live (55 tables, 116 rows, 15 migrations, grants) |
| 2026-12-29 | local, pre-migrate (db only) | 272 KB | 0.1 s | 0.7 s | 0.4 s | 1.5 s | identical to live |
| 2026-12-29 | **pCloud**, `first-offsite` (m3 done-when), download 3.0 s | 284 KB | 0.1 s | 0.8 s | 0.4 s | 4.6 s | **identical to live** (+ schema ACL / default-privilege hash) |
| 2026-12-29 | **pCloud**, `m3-probe` (1 upload probe file), download 2.9 s | 344 KB | 0.1 s | 0.7 s | 0.3 s | 4.4 s | identical to live; probe file sha256 matches the original |
| 2026-12-29 | **pCloud → fresh postgres** (move drill, new volume, init from repo) | 344 KB | 3.4 s incl. download | 0.7 s | 1.2 s | 8.1 s | data, table grants, DB ACL, roles identical; `check-grants` empty; `dsr_app` can log in and read, DELETE on cities denied; uploads 1/1 + sha256 match |

Backup run times (2026-12-29): full 1.4 s (dump 0.3 s, uploads 0 files, encrypt 0.8 s); pre-migrate 0.8 s; full with
pCloud upload 5.7 s (upload 4.9 s, 348 KB). First upload checked: size and SHA-1 on pCloud equal the local file.
These are prelaunch sizes. Re-measure at about 1 GB or 100k rows (R3M3-8).

Planned, not built (m3 t7, DBA R3M3-6/-7):
- a monthly backup kept 12 months in `masar-backups/monthly/`; waits for the client's yes/no and pCloud space
- a free-space check before each backup (≥ 3 × the last bundle)
- uploads split out of the nightly bundle: a weekly full copy plus a sync of the immutable files

## 10. Migration rollback rules (p11, DBA review 2026-12-29-p11-m1)
- **After go-live, rolling back a release with migrations = restore**: use the pre-migrate dump that `deploy.sh` takes before every
  migration (§9), not EF `Down()`. This applies to the p11 migrations in particular:
  - `P11AuditPlatformSettings` `Down()` fails by design once `PLATFORM_SETTINGS` audit rows exist (append-only log);
  - other `Down()`s drop the settings row and the lock data.

  If only the code must go back, roll back the image (`rollback.sh`) and keep the schema. The p11 schema is additive, and older
  code ignores it.
- `Down()` is for **scratch-database drills only**: `DSR_TARGET_DATABASE=<scratch> DbTool migrate --to <MigrationId>`. DbTool
  refuses a rollback without that variable and prints the database it is connected to.
- **New CHECK constraints on large tables** are added `NOT VALID` and then `VALIDATE CONSTRAINT`, so writers are blocked only briefly
  (pattern of `P11LockChecks`).
- **A new server** gets its grants from the `ProductionGrants` migration (p10 m4) during the first `migrate`; no manual
  `fix-grants-p8m2.sql` step. `check-grants.sql` must then pass before the deploy continues (drill:
  `docs/testing/runs/2026-12-31-r1-m4a.md` §A2).
