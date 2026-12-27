# UAT 01 Setup: staging, accounts and demo data (p8 M6)

Prepared 2026-12-23 on local staging. **No passwords in this file**: they are in
`%LOCALAPPDATA%\dsr\uat\uat-accounts.md` (this server, outside the repo).

## 1. Staging URLs and health check

| What | URL |
|---|---|
| Web (all roles) | http://localhost:5301 |
| API | http://localhost:5300 (`/health/live`, `/health`) |
| API docs (Scalar) | http://localhost:5300/scalar/v1 |

Check it is up: open http://localhost:5301 (sign-in page) and http://localhost:5300/health/live (answers 200).
**If it is down (e.g. after a server restart or when the run that started it ended), restart the last deployed build
without rebuilding**, from the repo root in PowerShell 7, API first:

```
pwsh scripts/deploy-api.ps1 -Environment staging -StartOnly
pwsh scripts/deploy-web.ps1 -Environment staging -StartOnly
pwsh scripts/deploy-worker.ps1 -Environment staging -StartOnly   # background jobs (digests, retention), if used
```

Then re-check the two URLs above. To build and deploy the current code instead, run the same scripts without
`-StartOnly` (redirect the output to a file, see `docs/testing/test-plan/02-environments-and-data.md` §1); `-Stop`
stops a service. Database: `dsr_staging`. Last redeploy: 2026-12-23 (UAT-06/10 fixes), smoke 41/0/10.

## 2. Accounts (passwords: local file only)

| Email | Role | Language | Notes |
|---|---|---|---|
| `uat-admin@dsr.local` | Admin | EN | sign-in needs an email code (MFA, §3) |
| `uat-client-ar@dsr.local` | Client | AR | owns the demo projects (§4); email verified |
| `uat-client-en@dsr.local` | Client | EN | no projects: the client creates the main flow here |
| `uat-designer@dsr.local` | Freelancer: Designer + Implementer | AR | all 16 services, 2 cities (Riyadh, Jeddah); hand-over to implementation is offered to this account |
| `uat-implementer@dsr.local` | Freelancer: Implementer only | EN | I-01..I-08, 2 cities; nothing assigned, fresh for the testers |

Sign-in: web http://localhost:5301 (clients and freelancers also by mobile app later). Freelancers and the admin were
created through the admin screens' API (invitation accepted by the script), the clients through the sign-up API.
There is no uat- mobile/OTP account: OTP sign-in needs a mobile number, see §3.

## 3. Codes from the dev outbox (no real email/SMS yet, CR-1)

The dev senders write every email and SMS as a JSON file under `%LOCALAPPDATA%\Platform\dev-outbox`:

| Need | Folder | File to open | Field |
|---|---|---|---|
| Admin sign-in code (MFA) | `email` | newest `*-uat-admin@dsr.local.json`, template `admin-mfa` | `code` |
| Email verification code | `email` | newest `*-<email>.json`, template `email-verification` | `code` |
| Password reset | `email` | newest `*-<email>.json`, template `password-reset` (name may differ) | token / code |
| Invitation link (new freelancer/admin) | `email` | `*-<email>.json`, template `invitation` | `token` (link `…/accept-invitation?token=…`) |
| OTP for mobile sign-in | `sms` | newest `*-<mobile>.json` | `code` |

Tip (PowerShell): `Get-ChildItem "$env:LOCALAPPDATA\Platform\dev-outbox\email" -Filter "*uat-admin*" | Sort-Object LastWriteTime -Descending | Select-Object -First 1 | Get-Content`.
Codes expire in minutes: request the code, then open the newest file. The test email addresses are not real, so no mail leaves the server.

## 4. Demo data (owner `uat-client-ar`)

| Project (title) | Status | What each role sees |
|---|---|---|
| UAT 1 - مسودة: فيلا حي النرجس | DRAFT | client: edit, add services, submit or delete |
| UAT 2 - Active: Riyadh apartment | ACTIVE: service 1 IN_PROGRESS (D-01, `uat-designer` accepted), service 2 SUBMITTED (D-02, unassigned) | admin: assign service 2 from the queue; designer: upload deliverable and deliver; client: follow progress, chat |
| UAT 3 - تسليم بانتظار العميل: مجلس | ACTIVE: service DELIVERED (D-03, round 1 link) | client: accept the delivery or request a revision (max 3 rounds); then hand-over to implementation, rating |

Left for the testers to do themselves: sign-up of a new client, a new project from the wizard (`uat-client-en`),
admin assignment of a fresh service, an implementation service and the double-acceptance hand-over, chat,
notifications, rating, dashboards, search, account settings, language switch AR/EN.
`PRJ-2026-000356` and `-000357` (CANCELLED, "QA City" as city) are left over from the first seed run and can be ignored.

## 5. Re-seed and reset

| Goal | Command (repo root) |
|---|---|
| Create what is missing (accounts, 3 projects only if `uat-client-ar` has none) | `pwsh scripts/uat-seed.ps1` |
| Fresh demo projects (drafts deleted, active services cancelled by admin, 3 new projects) | `pwsh scripts/uat-seed.ps1 -ResetProjects` |
| New passwords for the existing accounts | `pwsh scripts/uat-seed.ps1 -ResetPasswords` (rewrites the local file) |

The script talks to the API on :5300 and needs staging up. The first run on a new server resets the password of
`admin@dsr.local` through `DbTool` (staging secrets id `dsr-platform-api-staging`) to invite `uat-admin`; set
`QA_ADMIN_PASSWORD` to use the current one instead. History rows (status changes, audit) are never deleted, so a
reset leaves cancelled projects behind; there is no destructive reset on staging.

## 5a. Clean data (2026-12-23, PM decision)

Earlier QA runs left test entries on staging. They were **deactivated** (not deleted; they stay until the go-live
cleanup) through the audited admin API: 20 catalog services (`D-xxx` "QA P3M7 …"), 2 cities ("QA City …") and 2
styles ("qa-p3m6 styles …"). Testers now see the 16 real services (D-01..D-08, I-01..I-08), 25 cities, 10 property
types, 14 styles and 13 space types. `scripts/uat-seed.ps1` repeats this step on every run (names starting `QA ` / `QA-` / `QA_`,
case-insensitive; "Qatif" is not touched). The `uat-` freelancers kept their real cities and services, and the demo projects are unchanged.

## 6. Go-live cleanup

All `uat-*` accounts and their projects, history and chats must be removed before go-live (add the `uat-*@dsr.local`
pattern to `scripts/go-live-cleanup.ps1`; dev-only guard applies, run on a copy first as in the M5 test). The local
file `%LOCALAPPDATA%\dsr\uat\uat-accounts.md` is deleted after the UAT round. Passwords: never copy them into the repo,
docs, tickets or chat.
