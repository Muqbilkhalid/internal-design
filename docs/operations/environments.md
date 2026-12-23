# Environments, deploy and backups

Owner: DevOps. Status: p2 M5. Scripts are in `scripts/` (header comments hold every option), cloud-only Docker
files in `infra/cloud/`. **No Docker and no CI/CD** on the dev server (client decisions 2026-12-18). The cloud
provider is chosen later; until then dev and "staging" run on this Windows server (PowerShell 7.4+, .NET 10, Node 22,
PostgreSQL 17 native as service `postgresql-17`, `localhost:5432`).

## 1. Environments

| | Dev | Local staging | Cloud staging / production |
|---|---|---|---|
| Where | this server, from the working tree | this server, from a published build | Saudi-region cloud (provider not chosen) |
| When it exists | now | now | after the client chooses the cloud |
| API | `http://localhost:5189` (`dotnet run`, Development) | `http://localhost:5300` (published `Platform.Api.dll`, Staging) | container `api`, port 8080 behind the web container / load balancer |
| Web | `http://localhost:5180` (Vite dev server) | `http://localhost:5301` (`scripts/static-host.mjs`, `/api`, `/hubs`, `/health` proxied to 5300) | nginx container, HTTPS on the domain (`domain-ssl-email.md`, later) |
| Database | `dsr_dev` | `dsr_staging` | managed PostgreSQL 17, Saudi region |
| Secrets | user-secrets of the API project, id `dsr-platform-api` | user-secrets store `dsr-platform-api-staging` | the cloud's secret store, passed as env vars |
| Files on disk | `%LOCALAPPDATA%\dsr\dev` | `%LOCALAPPDATA%\dsr\staging` (`api`, `api-prev`, `web`, `web-prev`, `logs`, `run`, `backups`) | object storage |
| Redis, S3 | not used yet (section 6) | not used yet | managed Redis 7 + S3-compatible storage |

- Override the base folder with `DSR_DEPLOY_ROOT` (default `%LOCALAPPDATA%\dsr`).
- Port 5173 (Vite's default) is taken by another app on this server, hence 5180. Other taken ports: 5432 (PostgreSQL).
- Database roles (`dsr_owner`, application login, migrator, read-only, retention): `src/api/docs/database-setup.md`.
  `migrate.ps1` creates them and the secrets entries through `Platform.DbTool setup` when missing.

## 2. Dev quick start

```powershell
pwsh scripts/dev.ps1            # database + migrations + JWT key + API (5189) + web (5180), foreground
pwsh scripts/dev.ps1 -Detach    # same, in the background; logs in %LOCALAPPDATA%\dsr\dev\logs
pwsh scripts/dev.ps1 -Stop      # stops what -Detach started
pwsh scripts/dev.ps1 -SkipDb    # skip the database step
```

The first run runs `npm ci` and creates `dsr_dev`. Build/test checks: `scripts/build.ps1`, `test.ps1`, `check.ps1`
(`scripts/README.md`).

## 3. Staging deploy runbook (local, manual)

Run from the repo root on the release commit, after `pwsh scripts/check.ps1` passes. (The schema integration tests run
against the local `dsr_dev` database, not Docker; see `docs/build/m5-verification.md`.) `deploy-web.ps1` skips `npm ci`
when `node_modules` exists; with `-CleanInstall`, stop the dev servers first (`dev.ps1 -Stop`): a running Vite
locks files in `node_modules` and `npm ci` then fails halfway.

1. **Migrate** (creates the database and secrets on the first run): `pwsh scripts/migrate.ps1 -Environment staging`.
   First time only: add `-BootstrapAdmin` (creates `admin@dsr.local` with a random password that is never shown; set
   a known one with `DbTool set-password`, see the script notes).
2. **Back up** the current data: `pwsh scripts/backup-db.ps1 -Environment staging` (always before a deploy that
   carries migrations).
3. **API**: `pwsh scripts/deploy-api.ps1 -Environment staging`. Publishes Release, keeps the previous build in
   `api-prev`, starts the API on 5300 and waits for `/health/ready` = 200.
4. **Web**: `pwsh scripts/deploy-web.ps1 -Environment staging`. Builds with an empty `VITE_API_BASE_URL` (same origin),
   keeps `web-prev`, serves on 5301.
5. **Check**: open `http://localhost:5301`, sign in, `http://localhost:5300/health/ready`.

**Roll back the code:** `deploy-api.ps1 -Environment staging -Rollback` and/or `deploy-web.ps1 ... -Rollback`
(restarts the previous build; the failed one is kept as `api-failed`). Migrations are not reversed by this: if a
migration must be undone, restore the pre-deploy backup (section 5).

**Stop / start:** `deploy-api.ps1 -Environment staging -Stop`, same for `deploy-web.ps1`. The processes are plain
background processes and **do not survive a reboot**: after a restart run `deploy-api.ps1 -Environment staging
-StartOnly` and `deploy-web.ps1 -Environment staging -StartOnly` (no rebuild).

## 4. Secrets

- Never in git, docs or images. Each environment has its own .NET user-secrets store (table above); the scripts read it
  at run time and pass the values to the process as environment variables (`ConnectionStrings__Default`,
  `Jwt__PrivateKey`, optional `ConnectionStrings__Retention`). The API gets no migrator credentials.
- Migrator, backup and restore logins come from the same store (`ConnectionStrings:Migrator`).
- PostgreSQL admin (`claudelocal_admin`, only for creating/restoring databases): password from the Windows user's
  `%APPDATA%\postgresql\pgpass.conf` or, for one run, `PG_ADMIN_PASSWORD`.
- Cloud: values go in the provider's secret store and in `infra/cloud/.env` on the VM (not committed; names in
  `infra/cloud/.env.example`). Rotate the JWT key and database passwords when someone with access leaves.

## 5. Backup and restore (local staging)

- **Backup:** `pwsh scripts/backup-db.ps1 -Environment staging` → `pg_dump -Fc -Z 6` as the migrator with
  `--role dsr_owner` into `%LOCALAPPDATA%\dsr\staging\backups\dsr_staging-<yyyyMMdd-HHmmss>.dump`.
- **Retention:** dumps older than 14 days are deleted, the newest 3 are always kept (`-KeepDays`, `-KeepMin`).
- **Schedule:** by hand before every deploy; optionally daily with Windows Task Scheduler running the same command.
  Dumps sit on the same server, so they protect against mistakes, not against losing the server: copy them off the
  server if the data matters (the client decides where).
- **Restore test (do it after the first backup and monthly):**
  ```powershell
  pwsh scripts/restore-db.ps1 -Environment staging -File <dump> -TargetDatabase dsr_restore_check
  # inspect, then clean up:
  pwsh scripts/restore-db.ps1 -Environment staging -DropTarget -TargetDatabase dsr_restore_check
  ```
- **Replace staging with a dump:** stop the API (`deploy-api.ps1 -Environment staging -Stop`), `restore-db.ps1
  -Environment staging -File <dump> -TargetDatabase dsr_staging -Force` (drops the existing database), then
  `deploy-api.ps1 -Environment staging -StartOnly`.
- Dev has no backup routine; `backup-db.ps1 -Environment dev` works if needed.

## 6. Redis and S3-compatible storage

Neither is used by the code yet (SignalR backplane, OTP rate-limit counters and file storage come in later
builds; `tech-stack.md`). **Nothing is installed now.** Assumptions:

| | Local without Docker (when the code needs it) | Cloud |
|---|---|---|
| Redis 7 | Preferred: the code falls back to in-memory implementations (single instance needs no backplane or shared counters). If a real Redis is needed: Memurai (native Windows, Redis-compatible) or Redis on another machine | managed Redis 7 in the Saudi region, TLS on, private network only |
| S3 storage | Preferred: a filesystem implementation of the storage interface under `%LOCALAPPDATA%\dsr\<env>\files` (presigned URL flow stubbed by the API). If real S3 behaviour is needed: MinIO native Windows binary on a local port | S3-compatible bucket of a Saudi provider (private bucket, presigned URLs, server-side encryption), via `AWSSDK.S3` |

The Backend Developer decides the fallbacks behind the interfaces; this document is updated then. The cloud compose
file includes `redis` and `minio` only for a single-VM deployment; with managed services remove them and point the
`.env` values to the managed endpoints.

## 7. Cloud backup policy (applies when the cloud is chosen)

Draft; confirm with the DBA and the client once the provider is known.

| Item | Policy |
|---|---|
| Database | Managed PostgreSQL 17 with automatic backups and **point-in-time recovery** (target 7 days minimum, 14 preferred) |
| Snapshots | Daily full snapshot, kept 30 days; monthly snapshot kept 12 months (provider limits permitting) |
| Logical dump | Weekly `pg_dump` to a separate bucket in the same Saudi region, kept 8 weeks (guards against provider-level loss) |
| Object storage | Versioning on, 30 days of deleted-version retention; lifecycle rules follow the retention periods in `retention_policies` |
| Location | All backups stay in the Saudi region (PDPL); no copies abroad |
| Encryption | At rest (provider keys or customer-managed keys), in transit TLS; backup buckets private, access limited to the ops role |
| Restore drill | Quarterly: restore the latest snapshot into a scratch instance, run `Platform.DbTool verify` and a smoke login, record time taken and the result |
| Targets (proposal) | RPO 15 minutes with PITR, RTO 4 hours |
| Alerts | Failed or missing backup, backup older than 26 hours, storage above 80 % |
| Production | Restore and any backup setting change need an approved release phase and the client |

Retention of personal data (5 years / 24 months / 30 days / 12 months) is defined in the SRS; backups must not keep
purged data longer than 35 days after its purge date (assumption, to be agreed with the DBA).

## 8. Known limits

- `scripts/static-host.mjs` (Node built-ins only, so it never locks `src/web/node_modules`) is a local static host;
  it is not a production web server. The cloud uses nginx (`src/web/nginx.conf`).
- API and web processes are not Windows services: no auto-start after reboot, no restart on crash (run `-StartOnly`).
- Local staging and dev share the server and PostgreSQL instance; there is no HTTPS, domain or email sending locally.
- Port 5173 is used by another app; do not change the scripts to it.
- Cloud files (`infra/cloud/`, `src/api/Dockerfile`, `src/web/Dockerfile`) have never been built or run.

## 9. API docs (interactive)

An interactive page (Scalar) on top of the OpenAPI document, for trying the API in a browser. It is switched by the
setting `ApiDocs:Enabled`: **true** in `appsettings.Development.json` and `appsettings.Staging.json`, **false** in
`appsettings.json`, so **Production has neither the page nor `/openapi/v1.json`** (both answer 404).

| Environment | Page | OpenAPI document |
|---|---|---|
| Dev | http://localhost:5189/scalar/v1 | http://localhost:5189/openapi/v1.json |
| Local staging | http://localhost:5300/scalar/v1 | http://localhost:5300/openapi/v1.json |

How to try a protected call (admin example):

1. In the page, open `POST /api/v1/auth/login/email` and send the email and password.
2. The answer asks for the second factor. Read the code from the dev outbox: `%LOCALAPPDATA%\Platform\dev-outbox` (newest file), then send it (with the challenge from step 1) to `POST /api/v1/auth/mfa/verify`; `POST /api/v1/auth/mfa/send` re-sends the code.
3. Copy the `accessToken` from the answer.
4. Click **Authentication** (top of the page) → **Bearer** and paste the token (without the word `Bearer`).
5. Call any endpoint; the token is sent as `Authorization: Bearer <token>`. When it expires (short life), sign in again or use the refresh endpoint.

Endpoints that need no sign-in (sign-up, sign-in, health) have no lock icon. Use only dev/staging accounts. The
document declares the scheme `Bearer` (HTTP, JWT); the web client types (`src/web/openapi.json`, `npm run api:gen`)
are generated from the same document.
