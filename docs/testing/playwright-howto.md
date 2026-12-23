# Playwright browser checks: how to run

B1 web cases (32 of `b1-test-cases/02-web-cases.md`: the manual/not-run ones: WEB-03, 04, 07, 08, 11, 16–27, 29–35, 37–42, 43, 44),
each run in Arabic (`ar`, RTL, asserts `<html dir=rtl lang=ar>`) and English (`en`) = 64 tests. Code: `src/web/e2e/`,
config: `src/web/playwright.config.ts`. Chromium only, headless, one worker (the admin MFA codes and the dev outbox are shared).

## One-time setup (done on this server)
`cd src/web; npm install; npx playwright install chromium` (the browser is stored in `%LOCALAPPDATA%\ms-playwright`, not in the repo).

## How to run (no environment variable on the command line)
Start the API and web first (dev: `pwsh scripts/dev.ps1 -Detach`; staging: `docs/operations/environments.md`). Then, from `src/web`:

```
npm run e2e:dev -- --grep @group1 --project ar
npm run e2e:staging -- --grep @group4 --project en
npm run e2e:dev -- --list            # lists the 64 tests, runs nothing, no password step
```
`scripts/e2e.mjs <dev|staging> [playwright args]` makes a fresh random admin password in memory, sets it with Platform.DbTool
`set-password` (child process; `DSR_NEW_PASSWORD` and, for staging, `DSR_SECRETS_ID=dsr-platform-api-staging` in the child env), then
runs Playwright with `PW_BASE_URL`, `PW_API_URL`, `PW_ADMIN_EMAIL`, `PW_ADMIN_PASSWORD` in the child env only, and forwards all other
arguments and the exit code. The password is never printed or written to a file; each call sets a new one (needs `dotnet`).
MFA codes come from the dev outbox (`e2e/support.ts`).

Defaults: dev web `http://localhost:5180` + API `:5189`; staging web `:5301` + API `:5300`; admin `admin@dsr.local`. Optional overrides
(set by a person in the shell, not needed by QA): `PW_BASE_URL`, `PW_API_URL`, `PW_ADMIN_EMAIL`, `PW_OUTBOX_DIR`
(default `%LOCALAPPDATA%\Platform\dev-outbox`, shared by dev and staging).
The web origin must proxy `/api` to the API (dev Vite does; staging static host does) because the sign-in cookie is set through it.

## Spec groups (tags; each under about 2 minutes per language)
| Tag | File | Cases |
|---|---|---|
| `@group1` | `auth-links.spec.ts` | WEB-03, 04, 07, 08, 11, 23, 24, 25 |
| `@group2` | `mfa-resend.spec.ts` | WEB-26 (waits for the 60 s resend countdown, about 75 s) |
| `@group3` | `session.spec.ts` | WEB-27, 29 |
| `@group4` | `account.spec.ts` | WEB-16 to 22 |
| `@group5` | `admin-freelancers.spec.ts` | WEB-30, 31, 32, 33, 34, 35, 37 |
| `@group6` | `admin-manage.spec.ts` | WEB-38, 39, 40, 41, 42 |
| `@group7` | `cross-cutting.spec.ts` | WEB-43, 44 |

A shell command stops after 2 minutes by default (10 max): run one group and one language at a time (14 commands for all 64 tests).
Copy-ready (replace `e2e:dev` with `e2e:staging` for staging):
```
npm run e2e:dev -- --grep @group1 --project ar
npm run e2e:dev -- --grep @group1 --project en
npm run e2e:dev -- --grep @group2 --project ar
npm run e2e:dev -- --grep @group2 --project en
npm run e2e:dev -- --grep @group3 --project ar
npm run e2e:dev -- --grep @group3 --project en
npm run e2e:dev -- --grep @group4 --project ar
npm run e2e:dev -- --grep @group4 --project en
npm run e2e:dev -- --grep @group5 --project ar
npm run e2e:dev -- --grep @group5 --project en
npm run e2e:dev -- --grep @group6 --project ar
npm run e2e:dev -- --grep @group6 --project en
npm run e2e:dev -- --grep @group7 --project ar
npm run e2e:dev -- --grep @group7 --project en
npm run e2e:dev -- --grep WEB-26       # one case, both languages
```
The older per-file scripts (`npm run e2e:auth` etc.) still exist but need `PW_ADMIN_PASSWORD` in the environment: use `e2e:dev` instead.

## Results
- Console list per test; HTML report in `src/web/playwright-report/` (`npx playwright show-report`).
- On failure: screenshot, trace and error in `src/web/test-results/` (open a trace with `npx playwright show-trace <trace.zip>`).
  WEB-43 also saves one full-page screenshot per language and width.
- Record pass/fail per case id in `docs/testing/` (the QA Tester). Annotations in the report mark parts that are **not run** (real
  Google/Apple link, 5-minute and 15-minute expiry waits, live BR-22 case) or findings (WEB-31 has no services/cities/rating columns;
  WEB-29 records whether return-to works).
- Do not commit `test-results/`, `playwright-report/` or browser files (the Tech Lead adds them to `.gitignore`).

## Test data
Accounts are named `qa-p3m7-<case>-<run>-<n>@dsr.local` with random passwords kept in memory only. They stay in the database:
remove them before go-live with the other `qa-*` accounts. WEB-40 and WEB-41 create one QA catalog service (stopped at the end) and one
QA city (left deactivated); the catalog and lookups have no delete.

## Not validated yet
The specs compile and are listed (`--list`), but the dev API and web were not running when they were written, so the selectors
were not run against the live screens. Expect small selector fixes on the first run. The DbTool step of `e2e.mjs` was not run by the
Frontend Developer (no `dotnet`); the Tech Lead verifies it.
