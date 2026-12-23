# M5 verification: dev and local staging (p2 M5 t4)

Run by the Tech Lead on 2026-12-19 on the dev server (Windows Server 2022, PowerShell 7.7.1, .NET SDK 10.0.102,
Node 22.14.0, PostgreSQL 17.12 native on `localhost:5432`, **no Docker**). Cloud staging waits for the client's cloud
account (decision 2026-12-18), so "staging" here is the local staging of `docs/operations/environments.md` §1.
No passwords were printed or written: the scripts read the user-secrets stores and `pgpass.conf`.

## Results

| # | Check | Result |
|---|---|---|
| 1 | Dev in one command (`dev.ps1 -Detach`): DB + migrations + API 5189 + web 5180 | **PASS** (`/health/ready` 200, web 200) |
| 2a | `migrate.ps1 -Environment staging -BootstrapAdmin`: migrate + `verify` | **PASS** (`VERIFY OK`) |
| 2b | `deploy-api.ps1` / `deploy-web.ps1 -Environment staging` | **PASS** (5300 and 5301 `/health/ready` 200) |
| 2c | Sign-in against staging (admin + client, AR + EN) through the web host 5301 | **PASS** (4/4) |
| 3 | `backup-db.ps1` → `restore-db.ps1` into scratch DB, counts, drop | **PASS** (counts equal staging; scratch dropped) |
| 4 | `pwsh scripts/check.ps1` (full) | **FAIL, 4 steps, all known causes** (§5); api and web steps all PASS |
| 4b | API integration tests on local PostgreSQL (`-Integration`) | **PASS** after fixing `test.ps1` (20/20, §5.2) |

## 1. Dev: one command

```text
> pwsh scripts/dev.ps1 -Detach
>> Prerequisites
  dotnet 10.0.102, node v22.14.0, PostgreSQL on 5432: OK
>> Database dsr_dev
Pending migrations: none
Applied migrations: 20261218000000_InitialSchema
Jwt:PrivateKey already exists in the user-secrets (use --force to replace it).
>> API on http://localhost:5189
  /health/ready 200
>> Web on http://localhost:5180 (background)
Dev is up: web http://localhost:5180  api http://localhost:5189. Stop: pwsh scripts/dev.ps1 -Stop
[exited with code 0]

GET http://localhost:5189/health/ready -> 200 Healthy
GET http://localhost:5180/ -> 200 <!doctype html><html lang="ar" dir="rtl">…   (Vite dev server)

> pwsh scripts/dev.ps1 -Stop
stopped web (pid 15236)
stopped api (pid 7412)
```

**Finding (fixed in the docs):** when the caller reads the script's output through a pipe (`dev.ps1 -Detach | tail`,
as an agent or a CI runner does), the call doesn't return until the background processes stop. `Start-Process
-Redirect…` starts the children with handle inheritance, so they hold the caller's pipe. In a console, and with the
output sent to a file (`> log 2>&1`), the script returns at once; the deploy runs below used that.
`scripts/README.md` now says so. Not a defect for interactive use; a CI runner later must redirect to a file.

## 2. Local staging

### 2a. Database
```text
> pwsh scripts/migrate.ps1 -Environment staging -BootstrapAdmin
>> [staging] database dsr_staging
>> [staging] migrate
Pending migrations: none
Applied migrations: 20261218000000_InitialSchema
>> [staging] verify
tables (app, without history) : 49
active catalog services       : 16
confirmed retention policies  : 15
show_trgm(normalize_search('مجلس رجال')) <> '{}' : True
objects not owned by dsr_owner: 0
UPDATE service_status_history as dsr_app: rejected, SQLSTATE 42501: permission denied for table service_status_history
VERIFY OK
>> [staging] JWT signing key
Jwt:PrivateKey already exists in the user-secrets (use --force to replace it).
>> [staging] bootstrap admin admin@dsr.local
Admin user already exists: admin@dsr.local (password unchanged)
ADMIN role grant: already active
[staging] database ready.
```
(The database was created by the earlier, interrupted t4 run; this run proves the script is idempotent.)

### 2b. API and web deploy
```text
> pwsh scripts/deploy-api.ps1 -Environment staging > log 2>&1
stopped api (pid 13696)                     # the staging API left running by the interrupted run
>> [staging] dotnet publish (Release)
  … Platform.Api -> C:\Users\khaled\AppData\Local\dsr\staging\api-next\
>> [staging] start API on http://localhost:5300
[staging] API deployed: http://localhost:5300/health/ready 200 (pid 1172)

> pwsh scripts/deploy-web.ps1 -Environment staging > log 2>&1
>> [staging] npm run build
> tsc && vite build
✓ 2386 modules transformed.  … ✓ built in 1.20s
>> [staging] serve web on http://localhost:5301 (/api -> :5300)
[staging] web deployed: http://localhost:5301/ (pid 11084)

GET http://localhost:5300/health/ready -> 200 Healthy
GET http://localhost:5301/health/ready -> 200 Healthy      (proxied by static-host.mjs)
GET http://localhost:5301/ -> 200 <!doctype html><html lang="ar" dir="rtl"> … <title>Masar</title>
```

### 2c. Sign-in against staging
The M3 check (`docs/build/m3-verification.md` §5) was reused against the deployed web host, so the requests go through
its `/api` proxy to the staging API. `DSR_SECRETS_ID=dsr-platform-api-staging` points `set-password` at the staging
database, and a separate test client is used: `DSR_SECRETS_ID=dsr-platform-api-staging VERIFY_CLIENT_EMAIL=m5-verify-client@dsr.local
npm run verify:signin -- http://localhost:5301` (run from `src/web`).
```text
GET http://localhost:5301/health/live -> 200
set-password admin@dsr.local: exit 0 (Password updated.)
POST /api/v1/auth/register/email m5-verify-client@dsr.local -> 201
LIVE admin ar dir=rtl -> /admin     ✓ 2516ms
LIVE client ar dir=rtl -> /client   ✓ 809ms
LIVE admin en dir=ltr -> /admin     ✓ 701ms
LIVE client en dir=ltr -> /client   ✓ 712ms
 Test Files  1 passed (1)
      Tests  4 passed (4)
```
Side effects on staging: the staging admin now has a random password nobody knows (set a known one with
`DbTool set-password` when needed), and the test client `m5-verify-client@dsr.local` exists.

## 3. Backup and restore
```text
> pwsh scripts/backup-db.ps1 -Environment staging
>> [staging] pg_dump dsr_staging -> C:\Users\khaled\AppData\Local\dsr\staging\backups\dsr_staging-20261219-130448.dump
backup written: …\dsr_staging-20261219-130448.dump (233,095 bytes)
>> [staging] retention: keep 14 days, at least 3 dumps
2 dump(s) kept in C:\Users\khaled\AppData\Local\dsr\staging\backups

> pwsh scripts/restore-db.ps1 -Environment staging -File <dump> -TargetDatabase dsr_restore_check -Force
>> drop database dsr_restore_check
>> create database dsr_restore_check
>> pg_restore …dsr_staging-20261219-130448.dump -> dsr_restore_check
restored; check: app tables=50, catalog_services=16, users=3

# same query on the source (psql as claudelocal_admin, SET ROLE dsr_owner):
staging: app tables=50, catalog_services=16, users=3

> pwsh scripts/restore-db.ps1 -Environment staging -DropTarget -TargetDatabase dsr_restore_check
dropped dsr_restore_check
> psql … -c "select datname from pg_database where datname like 'dsr%'"
dsr_dev
dsr_staging
```
**Fix made:** the first restore's check line printed `SET 50|16` (psql echoed the `SET ROLE` tag and showed no user
count). `restore-db.ps1` now runs psql with `-q` and prints labelled table, catalog and user counts (line 58–59);
the second restore above shows the fixed output.

## 4. Stopped processes
```text
> pwsh scripts/deploy-web.ps1 -Environment staging -Stop
stopped web (pid 11084)
> pwsh scripts/deploy-api.ps1 -Environment staging -Stop
stopped api (pid 1172)
GET :5189, :5180, :5300, :5301 -> connection refused (nothing left running)
```
Dev was stopped in §1. Files changed in this run: `scripts/restore-db.ps1` (§3), `scripts/test.ps1` (§5.2),
`scripts/README.md`, `docs/README.md`, this file.

## 5. `pwsh scripts/check.ps1`
pwsh was allowed (Bash → `pwsh -NoProfile -File scripts/check.ps1`), so the open point from M2 is closed: the script
itself runs here.
```text
repo   ignored files  FAIL   tracked but ignored: .claudelocal-backup/2026-12-17/… (7 files)
repo   secret scan    PASS   basic patterns; gitleaks with CI later
api    restore        PASS
api    format         PASS
api    build          PASS   (-warnaserror, Release)
web    install        PASS
web    lint           PASS
web    typecheck      PASS
web    build          PASS
mobile tooling        FAIL   'flutter' is not on PATH
api    unit tests     PASS   (UnitTests 25/25, ArchitectureTests 4/4)
web    unit tests     PASS   (13 passed, 4 skipped = the live sign-in tests, run in §2c)
mobile tooling        FAIL   'flutter' is not on PATH
api    vuln audit     PASS
web    vuln audit     PASS
mobile outdated       FAIL   'flutter' is not recognized
api    migration test SKIP   run with -Integration before merging migrations
4 step(s) FAILED
```
### 5.1 The four failures
- **mobile (3 steps):** no Flutter SDK on this server (decision 2026-12-19, M4 is code-only; the client runs
  `src/mobile/README.md` §8). Expected; not an M5 defect. Until Flutter is installed, run `check.ps1 -App api` and
  `-App web` here.
- **repo ignored files:** `.claudelocal-backup/` (the 2026-12-17 originals of the split documents) was committed in
  `aad8236 first commit` and is now in `.gitignore`. Fix: `git rm -r --cached .claudelocal-backup` in the next commit;
  the files stay on disk. **Not done in this run** because it changes the index and commits were not allowed. Open
  point for the client/PM.

### 5.2 API with `-Integration`
First run `pwsh scripts/check.ps1 -App api -Integration`:
```text
Passed!  - Failed: 0, Passed: 25 - Platform.UnitTests.dll
Passed!  - Failed: 0, Passed:  4 - Platform.ArchitectureTests.dll
Passed!  - Failed: 0, Passed: 20, Duration: 13 s - Platform.IntegrationTests.dll
[PASS] api     test+integr
[FAIL] api     docker         Integration tests need Docker (Testcontainers PostgreSQL 17)
[PASS] api     vuln audit
2 step(s) FAILED        (docker + the repo ignored-files step of §5.1)
```
The integration tests already run on the native PostgreSQL, but `test.ps1` still failed a leftover "needs Docker"
step. **Fix:** that step was removed from `scripts/test.ps1` (and its example comment updated); `scripts/README.md`
now lists native PostgreSQL 17 instead of Docker. Re-run:
```text
> pwsh scripts/test.ps1 -App api -Integration
Passed!  - Failed: 0, Passed: 25 - Platform.UnitTests.dll
Passed!  - Failed: 0, Passed:  4 - Platform.ArchitectureTests.dll
Passed!  - Failed: 0, Passed: 20, Duration: 11 s - Platform.IntegrationTests.dll
api test+integr PASS
All steps passed or were skipped.
```

## 6. Open points
1. Cloud staging and its backups wait for the client's cloud account (environments.md §7 holds the draft policy).
2. Untrack `.claudelocal-backup/` (§5.1) in the next commit, then `check.ps1` is clean apart from mobile.
3. Flutter is not installed here; mobile checks fail until the client runs the M4 checklist (or Flutter is installed).
4. Local staging processes are not Windows services (no auto-start after reboot; `-StartOnly`). Known limit, environments.md §8.
5. Callers that pipe the output of `dev.ps1 -Detach` / `deploy-*.ps1` must redirect it to a file (§1).
6. Redis and S3 storage are not installed (no code uses them yet; environments.md §6).
