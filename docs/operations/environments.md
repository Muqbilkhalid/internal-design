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

**Mobile access over Tailscale (staging only, p8 M6, client decision 2026-12-24):** staging's API listens on
`http://localhost:5300` **and** this server's Tailscale address `http://100.123.153.8:5300`. The list is
`ApiExtraHosts` of the staging entry in `scripts/_env.ps1`, and `deploy-api.ps1` turns it into `ASPNETCORE_URLS`.
There is no firewall change, because Tailscale's own inbound rule covers it. Dev and production never get this
setting. The iOS/Android **debug** builds allow plain http to that host only. Check it from the client's Mac:
`curl http://100.123.153.8:5300/health/ready` should answer `Healthy`. Details: `docs/testing/b5-mobile-mac.md`.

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
- Msegat SMS on staging (p9 M2): the client runs `pwsh scripts/sms-connect.ps1`. It asks for the user name and API
  key with hidden input, checks them on Msegat's balance endpoint, stores `Senders:Sms:Provider`,
  `Senders:Sms:Msegat:UserName` and `Senders:Sms:Msegat:ApiKey` in the staging store, and restarts the API. It prints
  only OK + the balance. `-Revert` goes back to the dev sender. `deploy-api.ps1` passes the keys only when all three
  are present; `-DevSms` forces the dev sender. Test without Msegat: `pwsh scripts/test-sms-connect.ps1`.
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

Redis is still not used by the code (SignalR backplane and shared counters fall back to memory on a single instance; `tech-stack.md`).
**Nothing is installed for it.** File storage now has two providers (p9 M1 t3): `Storage__Provider=Local` (default, the folder
`%LOCALAPPDATA%\Platform\uploads\<environment>` or `Storage__LocalRootPath`) and `S3` (`AWSSDK.S3`, settings `Storage__S3__*` in
`production-readiness/01-config-secrets-checklist.md` §5). Downloads always stream through the API's signed links, so the bucket stays private
and needs no CORS.

| | Local without Docker | Cloud |
|---|---|---|
| Redis 7 | The code falls back to in-memory implementations (single instance needs no backplane or shared counters). If a real Redis is needed: Memurai (native Windows, Redis-compatible) or Redis on another machine | managed Redis 7 in the Saudi region, TLS on, private network only |
| S3 storage | `Local` provider for normal dev and staging. To test the S3 code: `pwsh -NoProfile -File scripts/test-s3-local.ps1` starts **versitygw** (POSIX backend, `%LOCALAPPDATA%\dsr\tools\versitygw`, 127.0.0.1:9100, random keys per run) and runs the integration test. MinIO's community binaries are no longer served (HTTP 410, project archived), so `scripts/test-s3-minio.ps1` no longer works. `scripts/test-storage-copy.ps1` tries the local-disk to S3 copy tool the same way | S3-compatible bucket of a Saudi provider (private bucket, versioning, SSE, least-privilege policy on the prefix), `Storage__Provider=S3` |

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

## 9a. Test-support endpoint (staging/dev, for automated tests)

`GET /api/test-support/outbox/latest?to=<email|phone>&kind=otp|email` returns the newest code from the dev outbox
(`%LOCALAPPDATA%\Platform\dev-outbox`) as `{ code, link, token, template, sentAt }`; `kind=otp` reads the SMS files, `kind=email`
the email files (sign-up code/link, password reset, invitation, admin MFA). Rules:

- Exists only in Development or Staging **and** `TestSupport:Enabled=true` **and** `TestSupport:ApiKey` set. Otherwise the route is not
  mapped. In Production `TestSupport__Enabled=true` makes the API and the Worker refuse to start (`ProductionStartupGuard`).
- Header `X-Test-Support-Key: <key>` (constant-time compare). Missing/wrong key, unknown `kind`, nothing sent, or a recipient that is
  not a test recipient all answer **404**. Test recipients: emails starting `uat-` or `qa-`, any `*@dsr.local`, and phones listed in
  `TestSupport:AllowedPhones:0..n` (exact E.164). Anonymous otherwise; not in Scalar/openapi.
- The key is never in the repo: `scripts/deploy-api.ps1` reads `%LOCALAPPDATA%\dsr\secrets\test-support-key.txt` (generates a random one
  if missing) and passes it to the staging API as `TestSupport__ApiKey`. Tests read the same file, or the environment variable
  `DSR_TEST_SUPPORT_KEY` (set it from that file; on the Mac, copy the value into the shell, not into a file in the repo).
  Phone numbers used by tests are added in staging with `TestSupport__AllowedPhones__0`.
- Staging test phone (t27, 2026-12-24): `scripts/deploy-api.ps1` sets `TestSupport__AllowedPhones__0` to a fake KSA number
  (`+966500000099`, not a real line, not a secret) and the same number is the confirmed mobile of `uat-client-en@dsr.local` on staging.
  Mobile OTP tests: request the code for that number, then read it with `GET /api/test-support/outbox/latest?to=%2B966500000099&kind=otp`
  (header `X-Test-Support-Key`). Checked: request 202, test-support 200 with a 6-digit code.
- Over Tailscale (Mac): `http://100.123.153.8:5300/api/test-support/outbox/latest?...` (http, staging only).

## 10. Required production settings (names only)

In `Production` the API and the Worker check these at start-up (`ProductionStartupGuard`, B5 M1) and refuse to start with one
error that lists every problem (setting names, never values). Set them through the secret store or environment variables
(`:` becomes `__`). Other environments (Development, Staging) are not checked. Scalar and the OpenAPI document are always off in
Production, whatever `ApiDocs:Enabled` says.

| Process | Setting | Rule |
|---|---|---|
| API + Worker | `ConnectionStrings__Default` | required |
| API | `Jwt__PrivateKey` | required (ES256 key, PKCS#8 base64) |
| API | `Uploads__SigningKey` | required, at least 32 characters |
| API | `Scanner__Provider` | must be `ClamAv` (`DevStub` and empty are refused) |
| API | `Senders__Email__Provider`, `Senders__Sms__Provider`, `Senders__Push__Provider` | must name a real provider (empty, `Dev`, `DevStub`, `Fake`, `Logging`, `None` are refused); Email must be `Smtp`, Push must be `Fcm`; SMS must be `Msegat` (the guard's own Msegat checks come in p9 M2 t2) |
| API (and Worker with the dispatcher) | `Senders__Email__Smtp__Host`, `__FromAddress`; `__Security` not `None`; `__Password` when `__Username` is set | required when Email is `Smtp` |
| API | `Senders__Sms__Msegat__UserName`, `__ApiKey` (secrets), `__Sender`; optional `__BaseUrl`, `__TimeoutSeconds` (15), `__MaxAttempts` (3), `__LowBalanceWarning` (0 = off) | required when `Senders__Sms__Provider` = `Msegat`; startup names the missing setting, never its value. `Dev`/empty is accepted only in Development, Staging or prelaunch (`APP_MODE=prelaunch`) |
| API | `Sms__OtpCodeLength` (default 6, 4–8), `Sms__Templates__Otp__AR`, `Sms__Templates__Otp__EN` (must contain `{code}`; `{minutes}` optional) | in Production: length 6–8, sender not `auth-mseg`, text not `Pin Code is: {code}` (free test, staging only). Staging sets 4 / `auth-mseg` / that text in `appsettings.Staging.json` |
| API (and Worker with the dispatcher) | `Senders__Push__Fcm__CredentialsJson` or `__CredentialsPath` (file must exist); `__ValidateOnly` | credentials required; `ValidateOnly=true` refused |
| API | `Storage__Provider` | `Local` (default) or `S3`; anything else refused |
| API | `Storage__S3__Bucket`; `__AccessKey` + `__SecretKey` together or neither; `__ServiceUrl` an absolute URL when set | required when Storage is `S3` |
| API + Worker | `TestSupport__Enabled` | must not be `true` (test outbox endpoint is staging/dev only) |
| Worker | `ConnectionStrings__Retention` | required (purge login) |
| Worker | `Senders__Email__Provider`, `Senders__Push__Provider` | required only when `Notifications__DispatcherHost` = `Worker` |

Email (`Smtp`) and push (`Fcm`) are implemented (p9 M1); SMS (`Msegat`) is implemented (p9 M2). A new provider's
implementation must be registered in `Platform.Api/Program.cs` (and the Worker) and added to the guard before it can be named here.

## 11. SMS and code-lock settings in the database (p11, CR-2/CR-3)

From p11 the SMS and lock settings live in **one row, `app.platform_settings`**, edited on the admin page
(`/api/v1/admin/settings/sms`). Credentials are **never** in that row: they stay in the secret store as in §10.
- **Seed on first read:**
  - The first time the API reads the settings, it creates the row from configuration (`INSERT … ON CONFLICT DO NOTHING`):
    `Senders:Sms:Provider`, `Senders:Sms:Msegat:Sender`, `Sms:OtpCodeLength`, `Sms:Templates:Otp:AR/EN`, `Sms:OtpMaxAttempts`.
  - Security defaults: 3 failed codes before a lock, 1440 lock minutes, support email `support@masar-tech.io`.
  - After that the **database wins**; the config values are only a fallback if the row can't be read.
  - Staging therefore keeps 4 digits, `auth-mseg` and `Pin Code is: {code}`.
- **Applied without a restart:** a save clears the in-memory copy at once. Another API instance would pick it up within 60 s
  (prod runs 1 instance).
- **Production:**
  - The admin page refuses provider `Dev`, sender `auth-mseg`, the free-test text and a length below 6
    (`not_allowed_in_production`).
  - At startup the guard checks both the config (§10, still needed because the first start seeds from it) and the values in force.
- **New setting `Sms:TestSendPerHour`** (default 5): test SMS per admin per hour from the page. It is counted in memory,
  so it assumes one API instance.
- **Code rules:** wrong tries per code and failed codes before a lock are read when a code is made; a change applies to new codes only.
  The lock is 24 h by default; an admin can unlock early (`POST /api/v1/admin/users/{id}/unlock`).
- **DbTool drills:**
  - `DSR_TARGET_DATABASE=<scratch db>` makes `info` and `migrate` use that database whatever the stored connection string says.
  - `migrate` prints `Connected database: …` and refuses if it doesn't match.
  - `migrate --to <MigrationId>` (rollback, runs `Down()`) is refused without `DSR_TARGET_DATABASE`.
  - Use it on scratch databases only (`docs/build/p11-m1-verification.md` "t5 drill log").
- **Rollback after go-live:** see `docs/operations/backup-restore.md` §10. Rolling p11 back after go-live = restore, not `Down()`.
