# 04 – Database go-live steps

Owner: DevOps with the DBA. Policy and targets: `backup-restore.md` (RPO 15 min, RTO 4 h in the cloud) and `environments.md` §7.
No passwords here: the DbTool and the secret store set them. The client (or the ops person) runs these on production.

## 1. Server and roles (before the first migration)

- Managed PostgreSQL **17**, Saudi region, private network only (no public address), SSL required, automatic backups + PITR on (at least 7 days, 14 preferred),
  `max_connections` sized with the rule in `01-…` §4, `log_min_duration_statement` = 1000 ms, deadlock and connection logging on.
  Database `dsr_prod` (name is a suggestion), encoding UTF8, ICU locale `und` (as the other environments), extensions the migrations need (`pg_trgm`, `unaccent`, `citext` if used: create them as the provider allows; check the first migration output).
- Roles (no superuser, createdb, createrole, bypassrls or replication; G4 in the grants script verifies it):

| Role | Used by | Login |
|---|---|---|
| `dsr_owner` | owns the schema and tables; run migrations and `fix-grants` with it | NOLOGIN or ops-only |
| `dsr_migrator` | the migration job | yes, short use |
| `dsr_app` | API and Worker (`ConnectionStrings__Default`) | yes |
| `dsr_retention` | Worker purge only (`ConnectionStrings__Retention`) | yes |
| read-only reporting user (optional) | DBA queries | yes, `SELECT` only |

Create them with `Platform.DbTool` (the same code as staging) or the provider's console; set passwords from the secret store. Never reuse the dev or staging passwords.

## 2. Grants: run `fix-grants-p8m2.sql` and audit

Run **after the first migration** (the tables must exist) and again after any restore that recreated roles:

```
psql "<admin connection, owner-capable>" -d dsr_prod -v ON_ERROR_STOP=1 -f infra/db/fix-grants-p8m2.sql
psql "<admin connection>" -d dsr_prod -f infra/db/audit-grants.sql        > audit-grants-prod.txt
psql "<admin connection>" -d dsr_prod -f infra/db/audit-grants-matrix.sql > audit-matrix-prod.txt
```

Notes: the script starts with `SET ROLE dsr_owner`, so the admin login must be a member of `dsr_owner`; it is idempotent. It
(G1) removes `PUBLIC` rights on schema `public`, (G2) revokes `DELETE` on 15 tables for `dsr_app` and keeps it on
`app.user_claims` and `app.user_tokens` (account deletion needs it, SEC-02), (G3) sets default privileges so new tables give `dsr_app` **SELECT only**,
(G4) fails if a `dsr_*` role has a forbidden attribute.
Verify (compare with the matrix recorded in `docs/database/reviews/2026-12-23-p8-m2.md` and the staging matrix):
- `PUBLIC-OBJ` lists nothing; `SCHEMA public`: `dsr_app`, `dsr_retention`, `dsr_migrator` have USAGE and no CREATE.
- `dsr_app` has no `DELETE` on the revoked tables; `dsr_retention` only has what the purge needs.
- Smoke: sign-in, create a project, delete an account (a test client), deactivate a freelancer: all work (the M4 condition from the DBA).
Keep both audit files with the release record, outside the repo.

## 3. Roles copy and uploads backup at the same point in time

1. **Roles copy:** `pg_dumpall -h <host> -U <admin> --roles-only --no-role-passwords -f roles-prod-<date>.sql`. On a managed service where `pg_dumpall` is not allowed, keep the role list and grants from the audit files instead. Store it in the backup bucket, never in git. Passwords come from the secret store.
2. **Point in time:** note one timestamp `T` (UTC). The database restore target is `T` (PITR) or a snapshot taken at `T`; the uploads copy must be the bucket/volume state at `T`.
   - Object storage: enable **versioning**, and copy or record the version listing at `T` (provider snapshot, replication to a second Saudi bucket, or `rclone`/`mc mirror` to a private backup bucket).
   - Local disk volume (the only storage the code has today, gap G-2): snapshot the volume at `T`, immediately after the database snapshot, with the API in read-only/maintenance for that minute, or accept that files uploaded between the two snapshots may be missing and list them with `created_at` > snapshot.
3. **Order for a consistent pair:** (a) start the database snapshot/dump, (b) record `T`, (c) snapshot/copy the uploads, (d) record the uploads checkpoint. Files newer than `T` in the copy are harmless extra files; files missing for rows older than `T` are the real risk, so (c) must come **after** (a).
4. Schedule: database = managed backups + PITR; daily snapshot kept 30 days; monthly kept 12 months; weekly `pg_dump -Fc` kept 8 weeks in a separate private Saudi bucket; uploads: versioned bucket plus a daily copy kept 30 days. Everything stays in the Saudi region and is encrypted. Alerts: `03-…` §4.
5. Before every migration and deploy: a manual dump and the uploads marker (`02-…` §2 step 2).

## 4. Connection and performance settings to check on the first day

- `SELECT count(*), state FROM pg_stat_activity GROUP BY state` while the API runs: total must stay under the pool rule.
- Leading-`%` search: the DBA's note from p5 M2 says to fix it before go-live (`docs/database/reviews/2026-12-21-p5-m2.md`); confirm the trigram indexes exist on production.
- Re-measure the admin queries at production volume after the first week (carry-over from B4; the B5 test was fine at 81,000 services).
- `autovacuum` on (managed default); `track_io_timing` optional.

## 5. Restore test (before go-live, then quarterly)

On a **scratch instance** (never over production):
1. Restore the latest snapshot or PITR to a chosen `T`; restore the uploads at the same `T`.
2. Recreate or check the roles, run `fix-grants-p8m2.sql`, set passwords from the secret store.
3. Run the verify queries in `backup-restore.md` §6 (row counts by table, latest migration, last audit/history rows) and compare with production.
4. Start one API instance (guard settings) against the scratch DB, run the read-only smoke list from `02-…` §1 step 8, open three projects with attachments and download a file from each (proves the pair is consistent).
5. Time every step against the RTO (4 h). Record date, durations, result in `docs/operations/` (restore log) and delete the scratch instance.

## 6. After go-live

- The retention job (Worker) purges per `retention_policies`: confirm the first purge lines in the log and that chat/notification/outbox/device rows older than their periods go.
- `qa-*` rows: cleaned by the script in `05-…` before opening, never after real users exist.
- Re-run `audit-grants-matrix.sql` after **every** release that has a migration and compare (`02-…` §2 step 3).
