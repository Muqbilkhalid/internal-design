# Test runs (`docs/testing/runs/`)

One report per run of `scripts/test-all.ps1`: `<yyyy-MM-dd-HHmm>.md`. Mobile-only runs of `scripts/mobile-e2e.ps1` write `mobile-<date>.md` here too.

## Command

`pwsh scripts/test-all.ps1 [-Only a,b] [-Skip a,b] [-K6 [-K6Profile smoke|load|spike] [-K6Api <staging url>]] [-SkipMobile]`

Local use on this server (not CI/CD). Suites run in this order and the run continues after a failure:

| Suite | What | Needs |
|---|---|---|
| `api-unit`, `api-arch`, `api-integration` | `dotnet test` per project in `src/api/tests` (trx counts) | PostgreSQL 17 (integration) |
| `web-typecheck`, `web-lint`, `web-vitest` | `npm run typecheck / lint / test` in `src/web` | node_modules |
| `smoke` | `scripts/smoke.ps1 -Environment staging` | staging up (API :5300, web :5301) |
| `browser` | Playwright B1–B4, AR + EN, Chromium headless, all `e2e/*.spec.ts` except `tmp-probe` and `b5-a11y`, through `scripts/e2e.mjs staging` | staging up |
| `uat` | Playwright `e2e/uat` (probe, survey, cleanup specs excluded) through `scripts/uat-run.mjs` | staging up, `%LOCALAPPDATA%\dsr\uat\uat-accounts.md`, test-support key |
| `k6` | `tests/load` on staging, **only with `-K6`**; any URL other than `http://localhost:5300` / `:5310` is refused (exit 2, nothing runs) | k6, staging up |
| `mobile` | `scripts/mobile-e2e.ps1` on the Mac (Android emulator + iOS simulator); `-SkipMobile` leaves it out | Mac reachable by ssh, key + accounts files |

A suite whose prerequisite is missing is **SKIP** with the reason. Checks that need providers (Firebase push, Apple/Google sign-in,
Msegat SMS, real email) are always listed under "Skipped". Exit code 1 if any suite FAILs.

## Secrets

The test-support key comes from env `DSR_TEST_SUPPORT_KEY` or `%LOCALAPPDATA%\dsr\secrets\test-support-key.txt` (`docs/operations/environments.md` §9a)
and goes to child processes through the environment only; it is removed from every excerpt. Reports hold no secrets. Raw logs are in
`%TEMP%\dsr-test-all\<stamp>\` (outside the repo). Every process the script starts is stopped before it ends; staging is left running.

## Notes

- `smoke` and `browser` reset the `admin@dsr.local` password on staging (as before); `uat` creates `qa-p8m6-*` data (go-live cleanup).
- Don't run `mobile` while another run uses the Mac; pass `-SkipMobile`.
- Status: the script was written in p8 M6 t19 but **not yet executed** (the QA run could not start nested `pwsh`); first run and its known failures go in the report of that run.
