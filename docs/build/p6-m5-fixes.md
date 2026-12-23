# p6 M5 t4: backend fixes from B3 QA

Source: `docs/testing/b3-results.md` §Bugs. No migration. No commits.

## B3-BUG-03 (High): parallel accept-delivery, loser got 500
- **Root cause:** the loser's save hit the `delivery_rounds` guard trigger ("a delivered round is frozen", SQLSTATE 42501) because the winner had already set the round to ACCEPTED. `IsConcurrencyConflict` knew only 23505 / 40001 / 40P01, so the `DbUpdateException` became 500. Reproduced in a test, not guessed.
- **Fix (central):** `ServiceWorkflowService.IsConcurrencyConflict` also treats 42501 as a lost race. Every service action saves through `SaveAsync`, and `RatingService` uses the same helper, so all map to 409 `status_changed`.
- **Files:** `src/Platform.Modules.Assignments/Application/ServiceWorkflowService.cs`.
- **Test:** `Parallel_accept_delivery_gives_one_200_and_one_409_never_500_B3_BUG_03` (4 rounds on fresh services, asserts 200 + 409).

## B3-BUG-04 (Medium): `rated: true` shown to the freelancer
- **Root cause:** `ToDtosAsync` set `rated` for every viewer.
- **Fix:** `rated` is computed for the CLIENT viewer only. Freelancers and admins get `false`. The field stays in the contract, so openapi is unchanged. The client's "rate" button is unchanged.
- **Files:** `src/Platform.Modules.Projects/Application/ProjectsService.cs` (`ToDtosAsync`).
- **Test:** `Rated_flag_is_false_for_the_freelancer_and_admin_even_when_rated_B3_BUG_04` (client sees true, freelancer and admin false). The existing P6M1-1 client test still passes.

## B3-BUG-01 (Medium): client could read a draft deliverable file
- **Root cause:** `ProjectFileAccessRule` lets the project's client read any file with the project id, whatever the purpose, so it bypassed `DeliverableFileAccessRule` (round not DRAFT).
- **Fix:** `ProjectFileAccessRule` skips purpose DELIVERABLE. Such files now follow the deliverable rule: the client gets them only once the round is no longer DRAFT. The uploader and admins are unchanged.
- **Files:** `src/Platform.Modules.Projects/ProjectsModule.cs`.
- **Test:** `Draft_deliverable_file_is_hidden_from_the_client_until_the_round_is_delivered_B3_BUG_01` (`/files/{id}`, `/url`, `/content`: client 403/404 while DRAFT, 200 after deliver; freelancer 200 throughout).
- Test clean-up in `B3DeliveryApiTests.DisposeAsync` now deletes the test users' files.

## Test counts (full run, native PostgreSQL)
| Project | Passed | Failed |
|---|---|---|
| Platform.UnitTests | 131 | 0 |
| Platform.ArchitectureTests | 6 | 0 |
| Platform.IntegrationTests | 183 (180 + 3 new) | 0 |

Build and tests ran into `workspace/art` (`-p:UseArtifactsOutput=true`) because the dev API (PID 7176) locked the normal `bin`.

## openapi
Unchanged: no route, DTO or field changes.

## Dev API
Not restarted by this run: stopping or starting processes was refused in this environment. The process on :5189 still runs the OLD code. Restart it (`dotnet run`, Development) before QA retests.
