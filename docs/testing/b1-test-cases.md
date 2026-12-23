# B1 test cases: Accounts & catalog (p3 M6 t1)

Version 1.0 · 2026-12-20 · QA Tester. Plan: [test-plan.md](test-plan.md). Scope: SRS v1.0 §3.1–3.3 **FR-01..FR-21**, **BR-01**,
**BR-22**, plus the audit rows AUD-06/08 and NFR-04 (OTP), FR-71 (AR/EN names) where B1 touches them. Nothing here has been
executed yet: every case is **not run** until the M6 execution task fills the result in the run file
`docs/testing/b1-runs/<date>-<env>.md` (to be created by that task).

| Part | File | Cases |
|---|---|---|
| 1 | [b1-test-cases/01-api-cases.md](b1-test-cases/01-api-cases.md): B1-API-01..B1-API-96 (HTTP, black box; some by integration test only) | 96 |
| 2 | [b1-test-cases/02-web-cases.md](b1-test-cases/02-web-cases.md): B1-WEB-01..B1-WEB-44 (AR + EN; marked Browser or HTTP) | 44 |
| 3 | [b1-test-cases/03-mobile-checklist.md](b1-test-cases/03-mobile-checklist.md): B1-MOB-01..B1-MOB-24 manual checklist for the client (no Flutter on this server) | 24 |

Traceability per FR/BR: [test-plan/04-traceability.md](test-plan/04-traceability.md) §4. B0 regression (SMK-01..SMK-41, with the
freelancer cases SMK-11, SMK-15, SMK-34 now runnable) is in part 1 §13.

## Conventions (all parts)

- `$API` = `http://localhost:5189` (dev) or `http://localhost:5300` (staging); `$WEB` = `http://localhost:5180` or
  `http://localhost:5301`. All API paths below start with `/api/v1`. Env column: **D** dev, **S** local staging.
- Priority: **P1** must pass for B1 acceptance, **P2** should pass, **P3** nice to have. Severity rules: test-plan/03.
- **QA accounts use the prefix `qa-p3m6-`**: emails `qa-p3m6-<role>-<stamp>@test.local`, full names `qa-p3m6 <role>`,
  mobiles `+9665` + 8 random digits (never a real person's), catalog code `D-9xx` / `I-9xx` with names starting `qa-p3m6`,
  lookup codes `qa-p3m6-*`. Clean up per §Clean-up. Passwords are generated per run (`DbTool set-password --generate`
  for the admin; others are chosen by the script) and kept in memory: never written to a file in this repo.
- **Codes and links come from the dev outbox** `%LOCALAPPDATA%\Platform\dev-outbox` (the dev senders write one file per
  "sent" email or SMS into `email\` and `sms\`; the file shows template name, recipient and data keys such as
  `code`, `token`, `link`). Take the newest file for the recipient. **Assumption A-1:** local staging uses the same dev
  senders and the same default folder (`SendersOptions.ResolveOutbox`, same Windows user) because `environments.md`
  states there is "no email sending locally" and names no other folder. First thing in the staging run: trigger one
  email and check a new file appears; if not, mark every code-dependent staging case "not run" and report it.
- Wait for the 60 s resend window where a case says so. OTP codes are valid 5 minutes.
- **Test-only cases** (marked **IT**): need data no HTTP endpoint can create yet (no project endpoints before B2) or a
  token the API never issues. They are verified by running the named xUnit test (`pwsh scripts/test.ps1` or
  `dotnet test --filter <name>`) and re-run over HTTP in B2.
- **Not testable here:** real Google/Apple tokens (client has no Firebase/Apple project yet), a real SMS/email provider,
  mobile devices. They are listed in part 3 and `manual-checklist.md`; result "not run" until the client reports.
- Staging runs the Release build deployed by `scripts/deploy-api.ps1` and `deploy-web.ps1`; the web there is same-origin
  with `/api` proxied. Dev web (:5180) proxies `/api` through Vite.

## Setup (run once per environment)

| Step | Dev | Staging |
|---|---|---|
| Start | `pwsh scripts/dev.ps1 -Detach > dev.log 2>&1` | `pwsh scripts/migrate.ps1 -Environment staging`, `deploy-api.ps1`, `deploy-web.ps1 -Environment staging` |
| Admin | `DbTool set-password --email admin@dsr.local --generate` | same with `DSR_SECRETS_ID=dsr-platform-api-staging` |
| Admin sign-in | password step, then the code from the outbox (`admin-mfa`) | same |
| Fixtures | `qa-p3m6-client-<stamp>` (register), `qa-p3m6-freelancer-<stamp>` and `-designer2` (admin creates, accepts invitation), `qa-p3m6-admin2-<stamp>` | same |
| Seed check | `DbTool verify`: 16 active catalog services | same |

## Clean-up

Dev: users `qa-p3m6-*` are removed by the M6 execution task (DbTool smoke clean-up extended to the prefix, or psql on
`dsr_dev`); catalog and lookup rows `qa-p3m6*` are deleted at the end of the run (other tests count the seeded catalog,
see `p3-m2-verification.md` §6 open point 2). Audit rows stay (append-only). Staging: users stay and are listed in the run
file for go-live cleanup (same rule as `qa-smoke-*`).
