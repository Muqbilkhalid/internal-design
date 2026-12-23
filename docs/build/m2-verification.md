# M2 verification (backend foundation)

Date 2026-12-19, local PostgreSQL 17 (`dsr_dev`, UTF-8, ICU `und`), no Docker. Commands run from the repo root with `dotnet`
only (`pwsh scripts/check.ps1` was not used; its steps are run directly below). `DbTool` = `dotnet run --project src/api/tools/Platform.DbTool --`.

## Fixes applied before the run (review `docs/database/reviews/2026-12-18-m2-migration.md`)

| Finding | Fix |
|---|---|
| M2-1 `normalize_search` deleted Arabic-Indic digits | Function in `Sql/01_identity_catalog_projects.sql` now strips only `[ً-ٰٟ]` and maps U+0660-0669 and U+06F0-06F9 to 0-9 (27 source / 26 target characters, tatweel last). Acceptance checks added to `04_seed.sql` (`'٢٠٢٥'` = `'2025'`, Persian digits, shadda, `فيلا ٢٠٢٥`). C# twin `Platform.SharedKernel.SearchText.Normalize` + `SearchTextTests`. ERD §3.8 updated. Unused copy `Migrations/Sql/001_*.sql` blanked (not embedded). Initial migration edited in place and `dsr_dev` reset. |
| M2-6 clean-up guards | `DbTool smoke` and the test clean-up in `AuthApiTests` refuse unless host is localhost and the database ends with `_dev` or `_test`. New `DbTool reset-dev` refuses unless it is `dsr_dev` on localhost. |

## 1. Fresh database

```
DbTool reset-dev      -> dsr_dev reset: schemas app and hangfire dropped and recreated (empty).
DbTool setup          -> Database 'dsr_dev' and roles dsr_owner, dsr_migrator, dsr_app, dsr_retention are ready.
DbTool migrate        -> Pending migrations: 20261218000000_InitialSchema
                         Applied migrations: 20261218000000_InitialSchema
DbTool verify         -> tables (app, without history) : 49
                         active catalog services       : 16
                         confirmed retention policies  : 15
                         show_trgm(normalize_search('مجلس رجال')) <> '{}' : True
                         objects not owned by dsr_owner: 0
                         UPDATE service_status_history as dsr_app: rejected, SQLSTATE 42501: permission denied for table service_status_history
                         VERIFY OK
DbTool bootstrap-admin --email admin@dsr.local -> Admin user created: admin@dsr.local ... / ADMIN role grant: added
DbTool set-password --email admin@dsr.local --generate -> Password updated. (password not recorded here)
```

## 2. Live API (Release build started with `dotnet Platform.Api.dll --urls http://localhost:5190`, stopped after the run)

`DbTool smoke --url http://localhost:5190 --admin-password <generated>` (tokens truncated):

```
register client       : 201  {"accessToken":"eyJhbGci...","expiresIn":900,...}
client sign-in        : 200  {"accessToken":"eyJhbGci...","expiresIn":900,...}
client wrong password : 401  {"type":".../unauthenticated","status":401,"code":"unauthenticated",...}
client GET /me        : 200  {... "roles":["Client"]}
client admin/clients  : 403  {"type":".../forbidden","title":"Forbidden","status":403,"code":"forbidden",...}
admin sign-in         : 200  {"accessToken":"eyJhbGci...","expiresIn":900,...}
admin admin/clients   : 200  {"items":[...],"page":1,"pageSize":2,"total":1}
smoke user removed
```

## 3. Build and tests

```
dotnet build src/api/Platform.slnx -c Release   -> 0 Warning(s), 0 Error(s)
dotnet test  src/api/Platform.slnx -c Release
  Passed!  - Failed: 0, Passed:  4, Skipped: 0, Total:  4 - Platform.ArchitectureTests.dll
  Passed!  - Failed: 0, Passed: 25, Skipped: 0, Total: 25 - Platform.UnitTests.dll
  Passed!  - Failed: 0, Passed: 20, Skipped: 0, Total: 20 - Platform.IntegrationTests.dll
```

## Not done / notes

- `scripts/check.ps1` was not run (pwsh is not available to the agent); the same steps were run directly.
- Other review findings (M2-2..M2-5, M2-7 and later) were out of scope for t5 and are still open.
- Background API processes started with a time limit stay alive until the limit; the one used here has exited.
