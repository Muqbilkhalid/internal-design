# p12 m1 t2 — API job validation (local dry run of the CI `api` job)

Date 2027-01-01 · done by the Tech Lead (the backend run was blocked by tool permissions for `initdb`/`pg_ctl`).

## How it was run
Script `workspace/p12-ci-check.ps1` (outside the repo) runs the steps of the `api` job in `.github/workflows/ci.yml`:
- a **throw-away PostgreSQL 17 cluster** (`initdb` in the workspace, port 5499, superuser `claudelocal_admin`,
  password `ci-only-not-secret`, ICU `und`), so the shared server, `dsr_dev`, staging and their role passwords
  were never touched;
- `dotnet restore Platform.slnx`, `dotnet build Platform.slnx -c Release --no-restore`;
- `bash infra/ci/db-setup.sh` (Git Bash) with the workflow's env vars (port changed to 5499);
- `bash infra/ci/jwt-key.sh` → `Jwt__PrivateKey`;
- unit, architecture, integration tests `--no-build -c Release --logger trx`, with **`APPDATA` and
  `LOCALAPPDATA` pointed at empty folders**: no user-secrets and no dev outbox, like a clean Linux runner. The
  connection strings came only from `ConnectionStrings__*`.
- The cluster was stopped at the end and nothing was left running.

## Results (final run)
| Step | Result | Time |
|---|---|---|
| restore / build Release | OK, 0 errors | 9 s / 62 s |
| db-setup.sh (roles, database, 21 migrations, check-grants) | OK, grants clean | 8 s |
| Unit tests | **369/369** | 10 s |
| Architecture tests | **6/6** | 6 s |
| Integration tests | **428/428** | 196 s |

Expected CI time for the api job is about 6–9 min (container start, SDK setup and a cold NuGet cache on the first run).

## Problems found and fixed (all CI-only; no app code changed)
| # | Found | Fix |
|---|---|---|
| CI-1 | `check-grants.sql` failed with `dsr_app_connection_limit_not_1_to_60`. The dev SQL sets 120; production uses 60 (DBA R3M3-4). | `db-setup.sh` sets `CONNECTION LIMIT 60` after the dev SQL. The full suite passes within the production limit. |
| CI-2 | 355 integration tests failed with `Jwt:PrivateKey is not configured`, because the key exists only in user-secrets. | New `infra/ci/jwt-key.sh` makes a **fresh throw-away ES256 key per run** (PKCS#8, base64). The workflow step masks it and passes it as `Jwt__PrivateKey`. It is not a secret and is never stored. |
| CI-3 | The test clean-up refuses databases not named `*_dev` (8 classes) or `*_dev`/`*_test` (the others). | The CI database is named **`dsr_dev`** inside the throw-away container, with no test changes. |
| CI-4 | Git Bash's openssl wrote a SEC1 key, which .NET `ImportPkcs8PrivateKey` refuses ("ASN1 corrupted data"). | `jwt-key.sh` converts explicitly with `openssl pkcs8 -topk8`, so it is right with any openssl. |
| CI-5 | The t1 workflow used the v4 actions (Node 20 runtime) and setup-dotnet's cache, which needs `packages.lock.json` files the repo doesn't have. | Bumped to checkout@v7, setup-node@v7, setup-dotnet@v6, upload-artifact@v7. The NuGet cache is now an explicit `actions/cache@v6` keyed on `Directory.Packages.props`, `*.csproj` and `global.json`. |

## Linux risks checked
- **Windows time-zone ids or hard-coded drive paths:** none in `src/api` (Grep for `FindSystemTimeZoneById`,
  `"Arab Standard Time"`, `C:\`).
- **`SpecialFolder.LocalApplicationData`** (DevSenders outbox, local uploads, DbTool storage-copy): on Linux this
  is `~/.local/share`. The suite passed with an empty, fresh folder. The one test that reads a real file
  (`FcmPushSenderTests` live check) is opt-in (`DSR_FCM_LIVE=1`) and returns early on CI.
- **TZ:** the workflow sets `TZ=UTC`, the same as the VPS. The run here used the Windows zone and passed.
- **Line endings:** `.gitattributes` forces LF for `*.sh`. Both CI scripts are called with `bash <file>`, so no
  executable bit is needed.
- **psql on the runner:** ubuntu-latest ships the PostgreSQL client (≥ 16). `\getenv` needs ≥ 15.
- **`OpenApiDocumentTests`** rewrites `docs/api/openapi.json` when it exists, as it does locally. In CI that only
  changes the checkout. This is harmless.

## Can only be proven on GitHub
- Case-sensitive file lookups at runtime (embedded resources and templates). None were found by search.
- The `postgres:17` image's ICU `und` collation. The same SQL works on the VPS's Debian postgres:17 image (p10).
- Run time and cache behaviour.
