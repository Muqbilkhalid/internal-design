# 02 Environments and test data

Runbook: `docs/operations/environments.md`. Scripts: `scripts/README.md`. No Docker on this server.

## 1. Environments

| Env | URLs | Database | Started by | Use |
|---|---|---|---|---|
| Dev | API `http://localhost:5189`, web `http://localhost:5180` (Vite) | `dsr_dev` | `pwsh scripts/dev.ps1 -Detach` (stop: `-Stop`) | developers; smoke; destructive tests allowed |
| Local staging | API `http://localhost:5300`, web `http://localhost:5301` (`/api`, `/hubs`, `/health` proxied to 5300) | `dsr_staging` | `migrate.ps1 -Environment staging -BootstrapAdmin`, `deploy-api.ps1`, `deploy-web.ps1 -Environment staging` | release-like runs, regression, client demo. **No destructive reset** |
| Integration test DB | native PostgreSQL `localhost:5432` | `*_test` (created by the tests) | `scripts/test.ps1 -App api -Integration` | integration tests |
| Cloud staging / production | to be defined | n/a | n/a | after the client picks a cloud provider (Q-1). The plan then adds a cloud run of the same cases |

Rules: the smoke and API tests may create data only with the prefix `qa-` in emails (e.g. `qa-client-001@dsr.local`)
so they can be found and removed; clean-up tools refuse any database that is not localhost and `_dev` / `_test`
(M2 guard). Never run clean-up on `dsr_staging`.
Callers that pipe the output of `dev.ps1 -Detach` or `deploy-*.ps1` must redirect it to a file (`> log 2>&1`),
otherwise the call does not return (m5-verification §1).

## 2. How each test run is started (scripts only)

| Step | Command (repo root) |
|---|---|
| Static + unit | `pwsh scripts/check.ps1 -App api` and `-App web` (mobile fails here: no Flutter) |
| Integration | `pwsh scripts/test.ps1 -App api -Integration` |
| Smoke dev | `pwsh scripts/dev.ps1 -Detach > dev.log 2>&1` then `pwsh scripts/smoke.ps1 -Environment dev` (script written in the next task) |
| Smoke staging | `deploy-api.ps1` / `deploy-web.ps1 -Environment staging` then `pwsh scripts/smoke.ps1 -Environment staging` |
| Web live sign-in | from `src/web`: `npm run verify:signin -- http://localhost:5301` (sets passwords through `DbTool set-password`) |
| Mobile | manual, `src/mobile/README.md` §8 |

## 3. Accounts and roles

| Account | Role | How it exists | Password |
|---|---|---|---|
| `admin@dsr.local` | Admin | `DbTool bootstrap-admin` (B0) | random, set per run with `DbTool set-password --generate` (staging: `DSR_SECRETS_ID=dsr-platform-api-staging`). Held in memory/user-secrets, never in files |
| `qa-client-<n>@dsr.local` | Client | `POST /api/v1/auth/register/email` | generated per run |
| `m3-verify-client@dsr.local`, `m5-verify-client@dsr.local` | Client | created by earlier verify runs | reset with `set-password` |
| `qa-freelancer-<n>@dsr.local` (Designer, Implementer, both) | Freelancer | **GAP in B0**: only `bootstrap-admin` and client registration exist; admin freelancer creation (FR-12) arrives in B1 | n/a |

Needed from B1 on: 1 admin (+ 1 second admin for FR-14), 3 clients (new, with projects, deactivated), 4 freelancers
(Designer only, Implementer only, both roles, deactivated), all with AR and EN as language.
Passwords, tokens and keys are never written into docs, test files or logs (CI-style secret scan is part of
`check.ps1`).

## 4. Test data

| Set | Content | Source |
|---|---|---|
| Seed (all envs) | 16 catalog services D-01..D-08, I-01..I-08 (SRS §6.1), lookups (§6.3), 15 retention policies, roles | migration seed `04_seed.sql`, checked by `DbTool verify` |
| Projects | one per type of journey: design only, implementation only (with own design files), both linked, several implementations linked to one design, draft never submitted | created by tests through the API |
| Text | Arabic with harakat and Arabic-Indic digits (`فيلا ٢٠٢٥`), long text at field limits, emoji, script/HTML injection strings, right-to-left mixed with English | fixtures in test code |
| Files | JPG, PNG, PDF, DWG, ZIP, MP4 small samples; one 100 MB+1 file (refused), one wrong-type file (`.exe`), one EICAR test string file for the scanner (B2) | fixtures (generated, not stored in git if > 1 MB) |
| Time | cases around 48 h reminder and 3-day inactivity use a controllable clock in integration tests (**assumption**: `TimeProvider` injected) | test code |
| Mobile numbers | `+9665xxxxxxxx` test numbers per SMS provider sandbox | after Q-3 |

Data rules: tests create their own data and do not rely on order; anonymized or synthetic data only (PDPL, NFR-13);
no production data in any test environment.
