# B0 smoke cases

Version 1.0 · 2026-12-19 · QA Tester (p2 M6 t1). Plan: `docs/testing/test-plan.md`. Run on **dev** (API :5189, web
:5180) and **local staging** (API :5300, web :5301). The automated cases are planned steps of `scripts/smoke.ps1`
(written in the next task; the step name is in the "Auto" column). No secrets in this file: passwords are generated per
run with `DbTool set-password --generate` and kept in memory.

Legend. **Auto** = planned `smoke.ps1` step; **Manual** = by a person; **GAP** = cannot be run in B0.
`$API` = `http://localhost:5189` (dev) or `http://localhost:5300` (staging). `$WEB` = `http://localhost:5180` or
`http://localhost:5301`. Priority P1 = must pass to accept B0. Requirement refs: FR / NFR in SRS v1.0.

## 1. Setup (before the cases)

| Step | Dev | Staging |
|---|---|---|
| Start | `pwsh scripts/dev.ps1 -Detach > dev.log 2>&1` | `pwsh scripts/migrate.ps1 -Environment staging -BootstrapAdmin`, then `deploy-api.ps1` and `deploy-web.ps1 -Environment staging` (each `> log 2>&1`) |
| Admin password | `DbTool set-password --email admin@dsr.local --generate` | same with `DSR_SECRETS_ID=dsr-platform-api-staging` |
| Test client | registered by SMK-10 (`qa-client-<stamp>@dsr.local`) | same |

## 2. API cases

| ID | P | Case | Precondition | Steps | Expected | Ref | Auto |
|---|---|---|---|---|---|---|---|
| SMK-01 | P1 | API liveness | API running | `GET $API/health/live` (no token) | 200, body `Healthy` | NFR-19 | `health-live` |
| SMK-02 | P1 | API readiness (DB reachable) | API + DB running | `GET $API/health/ready` | 200 `Healthy` | NFR-19 | `health-ready` |
| SMK-03 | P1 | Web host proxies health (staging only) | web :5301 up | `GET http://localhost:5301/health/ready` | 200 (proxied to 5300). Dev: not applicable, mark N/A | NFR-19 | `health-web-proxy` |
| SMK-04 | P1 | Seed: 16 catalog services | migrated DB | `DbTool verify` (or `psql` count of active catalog services) | `active catalog services : 16`, `VERIFY OK`; codes D-01..D-08, I-01..I-08 present | FR-18 | `seed-catalog` |
| SMK-05 | P2 | Seed: names in AR and EN, needs-a-design flags | SMK-04 | query catalog: every row has non-empty AR and EN name; I-01 and I-06 "needs design" = Yes, other I-xx Optional, D-xx n/a | all rows match SRS §6.1 | FR-18, FR-71 | `seed-catalog-details` |
| SMK-06 | P2 | Seed: retention policies and migration state | migrated DB | `DbTool verify` | 15 retention policies, 49 app tables, 0 objects not owned by `dsr_owner`, Arabic normalize check True | NFR-22 | `seed-verify` |
| SMK-07 | P2 | History is append-only | migrated DB | `DbTool verify` (UPDATE on `service_status_history` as `dsr_app`) | refused, SQLSTATE 42501 | NFR-21, AUD-04 | `seed-verify` (same step) |
| SMK-08 | P1 | Anonymous call is refused | API running | `GET $API/api/v1/me` without token | 401, problem+json code `unauthenticated` | NFR-02 | `anon-401` |
| SMK-09 | P1 | Admin sign-in | admin password set | `POST $API/api/v1/auth/login/email` with admin email + password | 200, `accessToken`, `expiresIn` 900; `GET /api/v1/me` → roles contain `Admin` | FR-01, FR-09 | `signin-admin` |
| SMK-10 | P1 | Client self sign-up and sign-in | API running | `POST /api/v1/auth/register/email` new `qa-client-<stamp>@dsr.local`; then `POST /login/email` | 201 then 200; `GET /me` → roles exactly `Client` | FR-01, FR-05 | `signup-client`, `signin-client` |
| SMK-11 | P1 | Freelancer sign-in | a freelancer account exists | create freelancer (FR-12), set password, sign in | 200, role `Freelancer` | FR-06, FR-09 | **GAP** (see §5) |
| SMK-12 | P1 | Wrong password | SMK-10 done | login with a wrong password | 401 `unauthenticated`; no token; same message for unknown email (no user enumeration) | NFR-03 | `signin-bad` |
| SMK-13 | P1 | Client on an admin endpoint | client token | `GET $API/api/v1/admin/clients` | **403** problem+json code `forbidden` | NFR-02, FR-09 | `client-403-admin` |
| SMK-14 | P1 | Admin on the same endpoint | admin token | same call | 200, `items`, `page`, `total`; list contains the client from SMK-10 | FR-15 | `admin-200-clients` |
| SMK-15 | P1 | Freelancer on an admin endpoint | freelancer token | same call | 403 | NFR-02 | **GAP** |
| SMK-16 | P2 | Token refresh and logout | client token pair | `POST /auth/refresh`, then `POST /auth/logout`, then refresh with the old token | new tokens; after logout the old refresh token is refused (401) | NFR-03 | `refresh-logout` |
| SMK-17 | P2 | Client registers with an existing admin email | admin exists | `POST /register/email` with `admin@dsr.local` | refused (4xx, not 201); admin role unchanged | FR-05, BR-01 | `signup-admin-email` |
| SMK-18 | P3 | Validation | API running | register with invalid email, short password, empty body | 400 problem+json with field errors; nothing created | NFR-03 | `signup-validation` |
| SMK-19 | P3 | Versioned API | API running | `GET $API/api/v1/me` works; `GET $API/api/me` | v1 path works; unversioned path 404 | NFR-20 | `api-version` |
| SMK-20 | P3 | Clean-up of test data | smoke ended | remove `qa-client-*` users (`DbTool smoke` clean-up, **dev only**; guard refuses non-`_dev`) | dev: users removed. Staging: `qa-` users stay and are listed in the run log | M2 guard | `cleanup-dev` |

## 3. Web cases (browser at `$WEB`)

| ID | P | Case | Precondition | Steps | Expected | Ref | Auto |
|---|---|---|---|---|---|---|---|
| SMK-30 | P1 | Default language is Arabic RTL | web up, no stored language | open `$WEB/` | `<html lang="ar" dir="rtl">`, Arabic labels, title Masar | FR-11, FR-69 | `web-index-rtl` (fetch HTML, check attributes) |
| SMK-31 | P1 | Switch to English | SMK-30 | click "English" on the sign-in page | `lang="en" dir="ltr"`, English labels; reload keeps English | FR-11, NFR-10 | `web-signin-en` (Vitest live: `verify:signin`) |
| SMK-32 | P1 | Admin sign-in in AR and EN | admin password set | sign in as admin in Arabic, sign out, again in English | lands on `/admin`; `dir` follows the language (rtl / ltr) | FR-01, FR-69 | `web-signin-admin-ar`, `-en` (`verify:signin`) |
| SMK-33 | P1 | Client sign-in in AR and EN | client exists | same as SMK-32 | lands on `/client`; dir rtl / ltr | FR-01, FR-69 | `web-signin-client-ar`, `-en` (`verify:signin`) |
| SMK-34 | P1 | Freelancer sign-in | freelancer exists | sign in | lands on `/freelancer` | FR-06 | **GAP** |
| SMK-35 | P1 | Wrong role on web: client opens `/admin` | client signed in | browse to `$WEB/admin` | not shown the admin screen; redirected to the client home or an "access denied" page (**assumption**: RoleGuard redirect) | NFR-02 | Manual (Playwright later) |
| SMK-36 | P1 | Wrong role on web: admin opens `/client` and `/freelancer` | admin signed in | browse to both | not shown; redirected as in SMK-35 | NFR-02 | Manual |
| SMK-70 | P1 | B2: projects list needs sign-in | API running | `GET $API/api/v1/projects` without a token | 401 | B2 auth | `projects-anon-401` |
| SMK-71 | P1 | B2: client lists own projects | smoke client signed in (SMK-10) | `GET $API/api/v1/projects` with the client token | 200 with a page | B2 projects | `projects-client-200` |
| SMK-72 | P1 | B2: web serves the project pages | web running | `GET $WEB/client/projects`; read the entry script | SPA served; bundle lists ProjectsListPage, WizardPage, ProjectDetailPage chunks | B2 web | `web-b2-projects-route` |
| SMK-37 | P1 | Anonymous user opens a protected route | signed out | browse to `$WEB/client` | redirected to the sign-in page | NFR-02 | `web-guard-anon` (HTML + route check) or Manual |
| SMK-38 | P2 | Sign-in validation and bad password | sign-in page | empty form; invalid email; wrong password | field messages, nothing sent for invalid input; "email or password is incorrect" (AR and EN); fields keep their values | FR-69 | Manual |
| SMK-39 | P2 | Western digits | any screen with a number | view in AR | digits 0–9, not ٠–٩ | FR-70 | Manual |
| SMK-40 | P2 | RTL mirroring | sign-in and home in AR | look at alignment, icon direction, back button side | labels start on the right, back/close on the right; no overlap or cut text; check at 360 px and 1366 px | FR-69, NFR-10 | Manual (Chrome only here) |
| SMK-41 | P2 | API down | web up, API stopped | try to sign in | clear "cannot reach the server" message, no blank page | NFR-06 (no-network) | Manual |
| SMK-42 | P3 | Other browsers | Edge, Safari, Firefox | SMK-30..SMK-33 | same results | NFR-09 | Manual by the client, **not run** by QA |

## 4. Mobile cases (MANUAL, by the client)

Flutter is not installed on this server (decision 2026-12-19), so these are **not run** by QA. The client runs
`src/mobile/README.md` §8 on an Android emulator/phone and an iOS simulator/phone against the dev API (`:5189`;
the emulator reaches it through `10.0.2.2`, see README §4/§5). Result goes to `docs/build/m4-verification.md` §5; QA
copies it into the smoke run file.

| ID | P | Case | Source (README §8 line) | Expected | Android | iOS |
|---|---|---|---|---|---|---|
| SMK-50 | P1 | Start in Arabic RTL | "Start" | loading screen, then sign-in in Arabic, right-to-left | not run | not run |
| SMK-51 | P1 | Language switch persists | "Language" | English LTR and back; kept after a full restart | not run | not run |
| SMK-52 | P2 | Validation | "Validation" | field messages; nothing sent | not run | not run |
| SMK-53 | P1 | Bad password | "Bad password" | error text in the chosen language; fields filled | not run | not run |
| SMK-54 | P1 | Client sign-in goes to Home | "Sign in" | greeting with the client's name, "No projects yet" | not run | not run |
| SMK-55 | P1 | Home in both languages | "Home in both languages" | 5 tab names change, layout mirrors | not run | not run |
| SMK-56 | P2 | Western digits | "Western digits" | 0–9 in Arabic | not run | not run |
| SMK-57 | P3 | Tabs | "Tabs" | 4 tabs show "Coming soon" | not run | not run |
| SMK-58 | P2 | Session restore | "Session restore" | reopen goes to Home | not run | not run |
| SMK-59 | P2 | Sign-out | "Sign-out" | returns to sign-in; stays there after reopen | not run | not run |
| SMK-60 | P1 | Wrong role (admin account in the client app) | "Wrong role" | "This app is for clients…" with sign-out, no tabs | not run | not run |
| SMK-61 | P2 | Offline | "Offline" | "Can't reach the server…", no crash | not run | not run |
| SMK-62 | P3 | Device sizes and font scale | NFR-09, NFR-11 (extra, not in README §8) | small phone and tablet, font scale 150 %: no cut text | not run | not run |

## 5. Gaps and notes

- **GAP-1 (SMK-11, SMK-15, SMK-34):** B0 has no way to create a freelancer. The API has only `auth/*`, `me` and
  `admin/clients`; `DbTool` has `bootstrap-admin` (admin only) and no freelancer command. FR-12 (admin creates a
  freelancer) arrives in B1. Options for the Tech Lead: add a `DbTool create-freelancer` command to B0 so the
  freelancer role can be smoke-tested now, or accept the gap until B1. Until then the "403 for freelancer" and
  freelancer-sign-in cases stay GAP, and the role guard for `/freelancer` is covered only by a unit test of
  `RoleGuard` (**assumption**: exists in the 13 web unit tests).
- Staging admin has a random unknown password after M5; SMK-09 and SMK-32 set a new one first (setup table).
- `smoke.ps1` must write its run to `docs/testing/smoke/<date>-<env>.md` (planned) with PASS / FAIL / GAP / not run per
  id and never print tokens or passwords.
- B0 accepted when all P1 automated cases pass on both environments, every failure is logged as a bug
  (`docs/testing/bugs/`), the mobile checklist is delivered to the client, and the GAP is recorded in the report.
