# p5 M5 verification: QA of B2 (test cases, browser checks, B1 regression)

Run 2026-12-21/22. Results: `docs/testing/b2-results.md` (per-id API results in `docs/testing/b2-results/01-api.md`).
Cases: `docs/testing/b2-test-cases.md` (206 cases: API 130, web 44, mobile 32).

## 1. Results per suite

| Suite | Environment | Pass | Fail | Blocked / skipped |
|---|---|---|---|---|
| B2 API cases (B2-API-01..130) | dev | 122 | 3 (S4: P5M5-3, -4, -5) | 5 blocked (49, 73, 98, 99, 107: B3-only states, psql/app-role access; covered by unit/integration tests) |
| Smoke `scripts/smoke.ps1` | staging | 25 | 0 | 10 skip (manual/mobile); run file `docs/testing/smoke/2026-12-22-staging.md` |
| B2 browser checks (AR + EN) | dev | 18/18 | 0 | 0 |
| B2 browser checks (AR + EN) | staging | 18/18 | 0 | 0 (after web redeploy, P5M5-6) |
| B1 regression (32 cases × AR/EN) | dev | 64/64 | 0 | 0 |
| B1 regression | staging | 63/64 | 1 (B1-WEB-40 AR, test data, P5M5-7) | 0 |
| API automated tests (Release) | local | 285 (118 unit, 4 arch, 163 integration) | 0 | 0 |
| B2 mobile checklist (B2-MOB-01..32) | client's Mac | – | – | 32 not run (no Flutter here) |

## 2. Bugs

| ID | Sev | Summary | Status |
|---|---|---|---|
| P5M5-1 | S2 | `POST /files` returned `scanStatus`/`purpose` lower case; contract and mobile expect `CLEAN`/`PROJECT_REFERENCE` | Fixed (`Platform.Modules.Files/Application/FileService.cs`), re-tested pass |
| P5M5-2 | S2 | Two parallel admin assigns: one 500 (unique violation) | Fixed: unique/serialization/deadlock → 409 `status_changed` (`Platform.Modules.Assignments/Application/ServiceWorkflowService.cs`, `tests/.../P5M5ConflictTests.cs`), re-tested 200 + 409 |
| P5M5-6 | S2 | Staging web still on the B1 build | Fixed by `deploy-web.ps1 -Environment staging` (the first chained deploy stopped after the API step) |
| P5M5-3 | S4 | `GET /projects/{id}/history` on a DRAFT returns 404, not an empty list | Open → M6 |
| P5M5-4 | S4 | `PATCH /me` accepts a missing or lower-case `preferredLanguage` | Open → M6 |
| P5M5-5 | S4 | Reassigned freelancer sees 2 of 8 history rows | Open: PM question (BR-27 visibility) |
| P5M5-7 | S4 | `e2e/admin-manage.spec.ts` (line ~81) reuses catalog codes on staging → B1-WEB-40 AR flaky | Open → M6 (test-only) |

No S1/S2 open.

## 3. Changes made in M5

- Backend (backend-developer, t7): the two S2 fixes above, new tests; notes in `docs/build/p5-m1-notes.md` "P5M5 fixes".
- Tech Lead: `tests/Platform.IntegrationTests/B2WorkflowApiTests.cs` queue check filtered by `projectId` (failed on a shared dev DB full of QA services).
- Deploys: staging migrated (backup `dsr_staging-20261221-234617.dump`), API + web redeployed; dev restarted. All servers stopped at the end.

## 4. Open points for M6

- `dotnet format --verify-no-changes` fails (whitespace only, e.g. `Program.cs`, `CatalogAdminService.cs`); `build.ps1` reports it.
- `deploy-api.ps1` keeps the caller's output pipe open (the started API inherits it), so chaining `deploy-api && deploy-web` hangs: run them separately or detach the child's output.
- Smoke has no B2 page check (missed P5M5-6): add one B2 route check.
- `/health` is not a route (401 from the auth fallback); health is `/health/live` and `/health/ready`.
- S4 bugs P5M5-3/-4/-5/-7 above.
- Go-live cleanup: `qa-p5m5-*` accounts and projects in `dsr_dev` (+ old QA catalog entries such as D-56); staging only got browser-run data from the specs.
- Mobile B2 checklist waits for the client's Mac.
