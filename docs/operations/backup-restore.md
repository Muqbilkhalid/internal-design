# Backup and restore runbook

Owner: DBA (local now) / DevOps (cloud). Written by the Tech Lead in p8 M2 (2026-12-23) from the restore drill in
`docs/database/reviews/2026-12-23-p8-m2.md` §3. Scripts: `scripts/backup-db.ps1`, `scripts/restore-db.ps1`
(details in `docs/operations/environments.md` §5). No passwords are in this document. The scripts read them from
user-secrets and `pgpass.conf`, and the cloud scripts read them from the secret store.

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
