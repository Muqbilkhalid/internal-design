# p6 M6 verification (B3 Tech Lead review)

Step 1 of 2 (the fixes). The review, staging deploy and demo script follow in step 2.

## 1. Fixes (2026-12-22)

| Task | Agent | What was done | Result |
|---|---|---|---|
| t1 | backend-developer | Old dev API on :5189 stopped (pid 21320); new build started with `dev.ps1 -Detach -ApiOnly`. The web dev server on :5180 was already running and was left alone | `/health/ready` 200 |
| t1 | backend-developer | **B3-BUG-02:** `GET /services/{id}/deliveries` lists rounds **newest first** (roundNo DESC). Tech Lead decision: SRS FR-66 and Q-DS-7 (timelines newest first). The web sorts the rounds itself; the mobile app uses the API order, so it now shows the newest first too. Changed: `Platform.Modules.Assignments/Application/ServiceWorkflowService.Delivery.cs` (`RoundDtosAsync`) | fixed, verified (B3-API-21, 41) |
| t1 | backend-developer | **B3-BUG-05:** `POST /client/handovers/approve` goes through `IdempotencyService`. The same key and body replays the first answer with `Idempotent-Replayed`; the same key with another body gets `idempotency_key_reused`. Changed: `Platform.Api/Controllers/DeliveryControllers.cs`. New tests `Batch_approval_honours_the_idempotency_key` and `Deliveries_are_listed_newest_round_first` in `tests/Platform.IntegrationTests/B3DeliveryApiTests.cs` | fixed, verified (B3-API-94) |
| t2 | qa-tester | Flaky `src/web/e2e/b2-client.spec.ts:92`: the status checks after the cancel clicks use `expect.poll` on the API state. The whole spec passed 10/10 twice (AR + EN) | stable |
| t2 | qa-tester | Case texts corrected: B3-API-11, 21, 36, 41, 116 in `docs/testing/b3-test-cases/01-api-cases.md`; B3-API-65, 116 in `01b-api-cases-handover-rating.md` | done |
| t2 | qa-tester | `docs/testing/b3-results.md` updated: **API 122/122**, no open B3 bug | done |

**Build and tests:** backend build clean; architecture 6, unit 131, integration 185, with 0 failures. Web `npm test`
passed 228 (4 skipped) and `npm run build` is green.

**Servers:** the dev API started for this step was stopped (`dev.ps1 -Stop`). The web dev server on :5180 was
already running before this step and was not touched.

Step 1 notes: the re-test reused the `qa-p6m5-` data prefix (the scripts hard-code it). `workspace/p6m5/t4.mjs`
now uses API :5189 by default.

## 2. Contract and code clean-up (t3)

- `src/web/openapi.json` re-exported from the running dev API (`node scripts/fetch-openapi.mjs <api-url>`, which now
  takes the URL as an argument). The batch approve's `Idempotency-Key` header is in it, the enums come from the
  generator and no hand edit is left. `npm run api:gen`: `schema.d.ts` changed only by that header. Web 228 pass
  (4 skipped), build green.
- P6M1-4: `Platform.Modules.Deliverables` and `Platform.Modules.Ratings` removed from the solution, the references and
  the architecture tests; backend build and 6/131/185 tests green. **Open:** both folders (`Class1.cs` + csproj
  only) are still on disk under `src/api/src/`, because this run could not delete files. Delete them by hand.

## 3. Staging release (t4)

| Step | Result |
|---|---|
| Backup | `%LOCALAPPDATA%\dsr\staging\backups\dsr_staging-20261222-155423.dump` (891 KB) |
| Deploy API | `deploy-api.ps1 -Environment staging`: :5300 `/health/ready` 200 |
| Deploy web | `deploy-web.ps1 -Environment staging`: :5301 |
| Smoke | **31 pass / 0 fail / 10 skip**; new B3 checks SMK-73 (deliveries 401 anon), SMK-74 (batch approve 401 anon), SMK-75 (client, unknown service 404, no 5xx) in `scripts/smoke.ps1` |

Staging was stopped after the demo walk-through (`-Stop`).

## 4. Review, demo and open points (t5, t6)

- Review: `docs/architecture/reviews/2026-12-22-b3.md`. Verdict **approved**; findings B3R-1..5, all Low or Info.
- Demo: `docs/build/b3-demo-script.md` (AR/EN, dev-outbox codes, no passwords). Walked through once on staging by
  API: **15/15**. The button names were not checked on screen.
- Open points:
  - delete the two empty module folders (B3R-1)
  - check the button names in the presenter's dry run (B3R-2)
  - mobile checklist B3-MOB-01..22 on the client's Mac
  - P6M2-5/-6 in B4
  - go-live clean-up `qa-p6m5-*` and `qa-p6m6-*`

**How to check:**
1. `pwsh scripts/deploy-api.ps1 -Environment staging -StartOnly`
2. `pwsh scripts/deploy-web.ps1 -Environment staging -StartOnly`
3. `pwsh scripts/smoke.ps1 -Environment staging`
4. Follow `docs/build/b3-demo-script.md`.
