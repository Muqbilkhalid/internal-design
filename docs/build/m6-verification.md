# M6 verification: B0 smoke tests on dev and local staging

Version 1.0 · 2026-12-19 · p2 M6 t2 (Backend Developer). Cases: `docs/testing/b0-smoke-cases.md` (SMK-01..SMK-62).
Run files: `docs/testing/smoke/2026-12-19-dev.md`, `docs/testing/smoke/2026-12-19-staging.md` (written by the script).
No password or token is written to any file or log: the script generates them per run and passes them through
environment variables.

## 1. Result

| Environment | PASS | FAIL | SKIP | Verdict |
|---|---|---|---|---|
| dev (API :5189, web :5180) | 21 | 0 | 14 | all automated cases pass |
| local staging (API :5300, web :5301) | 22 | 0 | 13 | all automated cases pass |

Staging has one more PASS than dev: SMK-03 (web host proxies `/health/ready`) is N/A on dev. **No product bugs found
(no BUG-M6-nn).** Script bugs found and fixed while writing it are in §5.

## 2. Commands

```powershell
# dev
pwsh scripts/dev.ps1 -Detach > dev.log 2>&1
pwsh scripts/smoke.ps1 -Environment dev
pwsh scripts/dev.ps1 -Stop

# local staging (already published; add a full deploy instead of -StartOnly after code changes)
pwsh scripts/deploy-api.ps1 -Environment staging -StartOnly > api.log 2>&1
pwsh scripts/deploy-web.ps1 -Environment staging -StartOnly > web.log 2>&1
pwsh scripts/smoke.ps1 -Environment staging
pwsh scripts/deploy-web.ps1 -Environment staging -Stop
pwsh scripts/deploy-api.ps1 -Environment staging -Stop
```
Options: `-ApiUrl` / `-WebUrl` (other host or port), `-SkipWebTest` (skip `npm run verify:signin`), `-LogDir`.
Exit code 0 = no FAIL, 1 = at least one FAIL, 2 = the API is not running (the message says how to start it).

What the script does: `DbTool verify` (SMK-04/06/07), `DbTool set-password` for `admin@dsr.local` (new random password
per run, so the old admin password is replaced), the API calls with `Invoke-WebRequest`, an HTTP check of the web
index, and `npm run verify:signin` last (live Vitest sign-ins in AR and EN; it resets the admin password itself).
Test accounts: `admin@dsr.local`, `qa-smoke-client@dsr.local` (API cases, reused on later runs: register answers 422
and the script resets its password), `qa-smoke-web@dsr.local` (web cases).

## 3. Results per case (same on both environments unless noted)

| ID | Step | Dev | Staging | Evidence |
|---|---|---|---|---|
| SMK-01 | health-live | PASS | PASS | 200 Healthy |
| SMK-02 | health-ready | PASS | PASS | 200 Healthy |
| SMK-03 | health-web-proxy | N/A | PASS | 200 through :5301 |
| SMK-04 | seed-catalog | PASS | PASS | 16 active catalog services, `verify` exit 0 |
| SMK-05 | seed-catalog-details | SKIP | SKIP | not automated (AR/EN names, needs-design flags): do by query, see §4 |
| SMK-06 | seed-verify | PASS | PASS | 49 tables, 15 retention policies, 0 objects not owned by `dsr_owner`, normalize True |
| SMK-07 | seed-verify | PASS | PASS | UPDATE on history refused, SQLSTATE 42501 |
| SMK-08 | anon-401 | PASS | PASS | 401 `unauthenticated` |
| SMK-09 | signin-admin | PASS | PASS | 200, expiresIn 900, roles Admin |
| SMK-10 | signup-client, signin-client | PASS | PASS | dev: 422 (account kept from the first run, password reset); staging: 201. Roles exactly Client |
| SMK-11 | signin-freelancer | GAP | GAP | no freelancer can be created in B0 (§4) |
| SMK-12 | signin-bad | PASS | PASS | 401, same answer for wrong password and unknown email |
| SMK-13 | client-403-admin | PASS | PASS | 403 `forbidden` |
| SMK-14 | admin-200-clients | PASS | PASS | 200, paged, lists the smoke client |
| SMK-15 | freelancer-403-admin | GAP | GAP | as SMK-11 |
| SMK-16 | refresh-logout | PASS | PASS | refresh token rotated; after logout old and new refresh tokens give 401 |
| SMK-17 | signup-admin-email | PASS | PASS | refused, 422 |
| SMK-18 | signup-validation | PASS | PASS | invalid email 400, short password 400, empty body 400 |
| SMK-19 | api-version | PASS | PASS | `/api/v1/me` 200, `/api/me` 404 |
| SMK-20 | cleanup | SKIP | SKIP | fixed `qa-smoke-*` accounts are reused, so nothing piles up; no DbTool command removes arbitrary users |
| SMK-30 | web-index-rtl | PASS | PASS | `<html lang="ar" dir="rtl">`, title Masar |
| SMK-31 | web-signin-en | PASS | PASS | client, English, `dir=ltr`, lands on `/client` |
| SMK-32 | web-signin-admin | PASS | PASS | admin AR rtl and EN ltr, lands on `/admin` |
| SMK-33 | web-signin-client | PASS | PASS | client AR rtl and EN ltr, lands on `/client` |
| SMK-34 | web-signin-freelancer | GAP | GAP | as SMK-11 |
| SMK-37 | web-guard-anon | PASS (partial) | PASS (partial) | proves only that the host serves the SPA for `/client`; the redirect to sign-in runs in the browser: still manual |
| SMK-35, 36, 38..41 | manual (browser) | not run | not run | no browser automation yet |
| SMK-42 | other browsers | not run | not run | the client |
| SMK-50..62 | mobile | not run | not run | manual by the client (Flutter not installed here, decision 2026-12-19) |

## 4. Gaps and open points
- **GAP-1 freelancer (SMK-11, 15, 34):** reported SKIP/GAP as decided by the Tech Lead; they stay open until B1 (FR-12).
  The "403 on the wrong role" check is covered for client → admin endpoint only. Admin → `/client` and `/freelancer`
  on the web (SMK-35/36) are manual.
- **SMK-37** is only half automated (see table). A Playwright run would close SMK-35, 36 and 37 (suggested for B1).
- **SMK-05** (catalog names and flags) is not automated: the API has no catalog endpoint in B0. Check by query on the
  database (16 rows, non-empty AR and EN names, I-01 and I-06 "needs design" = Yes) or wait for the B1 catalog API.
- **Mobile (SMK-50..62), other browsers (SMK-42):** by the client; results go to `docs/build/m4-verification.md` §5.
- **Side effects:** `admin@dsr.local` has a new random password nobody knows on both dev and staging (set a known one
  with `DbTool set-password`). Accounts `qa-smoke-client@dsr.local` and `qa-smoke-web@dsr.local` exist on both
  databases (plus `m3-verify-client@dsr.local` on dev and `m5-verify-client@dsr.local` on staging from earlier runs).
  They are test data: remove before go-live.
- **Stray files:** this run left `dev-smoke.log`, `smoke-dev.log`, `smoke-staging.log`, `dev-stop.log`, `stg-api.log` and
  `stg-web.log` in the repo root (output redirects; my tools could not delete them). They hold no secrets; delete them
  or add `*.log` to the root `.gitignore` (Tech Lead).
- **Ports:** after the runs `dev.ps1 -Stop`, `deploy-web.ps1 -Stop` and `deploy-api.ps1 -Stop` reported every process
  stopped. A run of `smoke.ps1 -Environment staging` afterwards exits 2 ("API not reachable at :5300"), so :5300 is
  free; :5189 was stopped the same way. The web ports 5180/5301 were not checked directly (the tools of this run could
  not call `Get-NetTCPConnection`): Tech Lead, please run `Get-NetTCPConnection -LocalPort 5189,5180,5300,5301 -State Listen`.

## 5. Bugs
Product bugs (BUG-M6-nn): **none**. Script bugs fixed during the work (not product bugs):
1. Every string result was read as FAIL (first dev run showed 21 FAIL with correct values): replaced by a `Fail` helper.
2. `application/problem+json` bodies came back as bytes, so 401/403 codes were not readable: decode the raw stream.
3. The `verify:signin` result lines were matched with a `✓` that is not on the same line: match the `LIVE … ->` lines
   and `Tests 4 passed (4)`.

## 6. How to re-run
Start the environment (commands in §2), run `pwsh scripts/smoke.ps1 -Environment dev|staging`, stop it. Each run
overwrites `docs/testing/smoke/<date>-<env>.md`. Needs PostgreSQL on :5432, the user-secrets of the environment
(`dsr-platform-api` for dev, `dsr-platform-api-staging`), the .NET SDK and `npm` (Node 22). The run takes about 3 minutes
(mostly `dotnet run` of DbTool and Vitest).
