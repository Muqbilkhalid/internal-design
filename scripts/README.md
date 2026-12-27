# Build and test scripts (replace CI until go-live)

Owner: Tech Lead. No CI/CD before the production release (client decision 2026-12-18); these scripts are the
checks. CI after go-live will call the same scripts. The environment and deploy scripts (p2 M5, no Docker) are listed
at the end; their runbook is `docs/operations/environments.md`, the verification run `docs/build/m5-verification.md`.

## Prerequisites
| Tool | Version | For |
|---|---|---|
| PowerShell | 7.4+ (`pwsh`, Windows/macOS/Linux) | all scripts |
| Git | 2.40+ | repo hygiene in `check.ps1` |
| .NET SDK | 10.0.x (pinned by `src/api/global.json`) | api |
| Node.js + npm | 22 LTS (pinned by `src/web/.nvmrc`) | web |
| Flutter | stable, pinned in `src/mobile/.fvmrc` or README | mobile (Android SDK for the APK compile check) |
| PostgreSQL | 17, native, `localhost:5432` | `-Integration` and the environment scripts (no Docker on the dev server) |

## Scripts
| Script | What it runs per app | Exit code |
|---|---|---|
| `build.ps1 [-App all\|api\|web\|mobile] [-Configuration Release]` | **api:** `dotnet restore` (`--locked-mode` when lock files exist), `dotnet format whitespace --verify-no-changes` (whitespace only, no style/analyzers), `dotnet build -warnaserror` · **web:** `npm ci`, `npm run lint`, `npm run typecheck`, `npm run build` · **mobile:** `flutter pub get --enforce-lockfile`, `dart format --set-exit-if-changed`, `flutter analyze --fatal-infos`, `flutter build apk --debug` | 1 if any step fails |
| `test.ps1 [-App …] [-Integration]` | **api:** `dotnet test` (unit; `Category!=Integration` unless `-Integration`), TRX + coverage in `TestResults/api` · **web:** `npm run test -- --run --coverage` (Vitest) · **mobile:** `flutter test --coverage` | 1 if any test fails |
| `check.ps1 [-App …] [-Integration]` | Pre-merge: tracked files matching `.gitignore` → fail; basic secret scan; then build + tests; dependency audit (`dotnet list package --vulnerable`, `npm audit --audit-level=high`, `flutter pub outdated`) | 1 if any step fails |

An app that is not scaffolded yet (no `*.sln/*.slnx`, `package.json` or `pubspec.yaml`) is reported **SKIP**, not
failed. A missing tool for a scaffolded app is a **FAIL**.

## Contract with the apps
- web `package.json` must define `lint`, `typecheck` and `test` (Vitest) scripts, plus `build`.
- API integration tests carry `[Trait("Category","Integration")]`; the migration apply test is one of them.
- Mobile config comes from `env/*.json` via `--dart-define-from-file`; only `env/*.example.json` is committed.

## When to run
- Before opening a PR: `pwsh scripts/check.ps1 -App <app>`; paste the summary table in the PR (git.md §4).
- PRs with migrations, Workflow or Identity code: `pwsh scripts/check.ps1 -App api -Integration`, re-run by the reviewer.
- Before a staging deploy (release branch): `pwsh scripts/check.ps1 -Integration` on the release commit.

**Background processes (deploy-api, deploy-web, dev -Detach):** `Start-DsrProcess` in `_env.ps1` starts them through
ShellExecute (`cmd.exe /c … > log 2> log`). `Start-Process -Redirect*` makes the child inherit the caller's stdout pipe,
so a chained command (`deploy-api.ps1; smoke.ps1`) waited until the API exited. If a run still hangs, run the deploy as
its own command, then the next one.

Changes to these scripts go through the Tech Lead (like the `.gitignore` files, git.md §7).

## Environment and deploy scripts (p2 M5)
| Script | What it does |
|---|---|
| `dev.ps1 [-Detach] [-Stop] [-SkipDb] [-ApiOnly]` | dev in one command: `dsr_dev` + migrations + JWT key, API on 5189, Vite on 5180 |
| `migrate.ps1 -Environment dev\|staging [-BootstrapAdmin]` | creates the database and secrets store when missing, migrates, `verify`, JWT key |
| `deploy-api.ps1 -Environment staging [-Rollback\|-Stop\|-StartOnly]` | publishes Release, starts it on 5300, waits for `/health/ready` |
| `deploy-web.ps1 -Environment staging [-Rollback\|-Stop\|-StartOnly\|-CleanInstall]` | builds the web, serves it on 5301 with `static-host.mjs` (`/api`, `/hubs`, `/health` → 5300); sends the SEC-10 security headers |
| `deploy-worker.ps1 -Environment staging [-Rollback\|-Stop\|-StartOnly]` | publishes the Worker, starts it with `ConnectionStrings:Default` + `:Retention` from the staging secrets (no port) and waits for "Application started" in `<root>\logs\worker.out.log` (p8 M5 t2) |
| `backup-db.ps1 -Environment staging` | `pg_dump -Fc` into `%LOCALAPPDATA%\dsr\staging\backups`, 14 days / min 3 kept |
| `restore-db.ps1 -Environment staging -File <dump> -TargetDatabase <db> [-Force] [-DropTarget]` | restores into a database and prints table, catalog and user counts |
| `go-live-cleanup.ps1 -Database <db> [-DryRun] [-BackupTaken] [-AllowLive] [-KeysFile] [-UploadsRoot <dir> [-DeleteFiles]]` | removes all QA data (runs `infra/db/go-live-cleanup.sql` in one transaction) and lists the upload keys to delete; `-DryRun` counts and rolls back; a real run needs `-BackupTaken`, and the live staging DB also `-AllowLive`. Guide: `docs/operations/production-readiness/05-go-live-cleanup.md` |
| `smoke.ps1 -Environment dev\|staging [-ApiUrl] [-WebUrl] [-OutboxDir] [-SkipWebTest]` | B0 smoke cases (SMK ids) on a running environment: health, seed (`DbTool verify`), sign-in admin (password + email MFA code read from the dev outbox; dev and staging share `%LOCALAPPDATA%\Platform\dev-outbox`) + client + freelancer (admin invitation accepted, account `qa-p3m6-freelancer@dsr.local`), 401/403, refresh, web AR/EN + RTL (`npm run verify:signin`). PASS/FAIL/SKIP table, run file in `docs/testing/smoke`, exit 1 on FAIL, 2 if not running. Resets the admin password each run. Run `migrate.ps1` before `deploy-api.ps1` (deploy does not migrate). See `docs/build/m6-verification.md`, `docs/build/p3-m6-verification.md` |
| `_env.ps1`, `_common.ps1` | shared helpers (dot-sourced, not run directly) |

Calling `dev.ps1 -Detach` or `deploy-*.ps1` from a tool that reads their output through a pipe (an agent, a future
CI runner): send the output to a file (`> log 2>&1`). The background processes inherit the pipe, so a piped caller
waits until they stop (see m5-verification.md).
