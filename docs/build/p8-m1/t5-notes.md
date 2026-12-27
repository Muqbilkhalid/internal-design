# p8 M1 t5: backup, redeploy staging, smoke

## Tests (`dotnet test -c Release`, src/api, all projects incl. integration, native PostgreSQL)
| Project | Passed | Failed |
|---|---|---|
| Platform.UnitTests | 167 | 0 |
| Platform.ArchitectureTests | 6 | 0 |
| Platform.IntegrationTests | 297 | 0 (4 min 9 s) |

## Backup
`C:\Users\khaled\AppData\Local\dsr\staging\backups\dsr_staging-20261223-095611.dump`, 1,581,740 bytes (`backup-db.ps1 -Environment staging`, outside the repo; 16 dumps kept).

## Deploy steps
1. `backup-db.ps1 -Environment staging`: OK (taken before the migration).
2. `migrate.ps1 -Environment staging`: OK, `VERIFY OK` (54 tables, 16 catalog services, 15 retention policies, 0 objects not owned by dsr_owner, 2 of 2 append-only triggers). Includes `20261224010000_B5ReferencePrefixIndex`.
3. `deploy-api.ps1 -Environment staging`: Release publish OK, `/health/ready` 200 on :5300 (pid 17524). Runs with `ASPNETCORE_ENVIRONMENT=Staging` (`scripts/_env.ps1`); the new ProductionStartupGuard did not block it.
4. `deploy-web.ps1 -Environment staging`: web build OK (includes t4 changes), served on :5301 (pid 16436). The shell could run node/npm, so no hand-off was needed.

## Smoke (`scripts\smoke.ps1 -Environment staging`)
**PASS 41, FAIL 0, SKIP 10** (same as the last run). Run file: `docs/testing/smoke/2026-12-23-staging.md`. Skips are the manual browser, other-browser and mobile cases.

## Open points
- The Worker (`Platform.Worker`) has no deploy script and was not started, so "Worker starts" is **not verified** on staging. Its guard is covered by the t2 tests only. Suggest the Tech Lead runs it once with the staging secrets (needs `ConnectionStrings:Retention`).
- The live bell badge browser check (B4-BUG-05) was left to the Tech Lead as agreed.
- I did not read the staging log files (folder outside the allowed paths); the evidence for startup is the `/health/ready` 200.
- Staging API and web are left running; I started no other server, browser or test runner.
