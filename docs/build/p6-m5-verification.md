# p6 M5 verification: B3 QA (Delivery & hand-over)

Date: 2026-12-22. Owner: Tech Lead. Phase p6 (B3), milestone M5.

## 1. Tasks

| Task | Agent | Result |
|---|---|---|
| t1 Staging deploy + smoke | devops / TL | done (before this run) |
| t2 B3 test cases + API run + P6M2-8 | qa-tester | 122 API + 22 mobile cases written; API run 118/4 before fixes |
| t3 Browser checks | qa-tester | 110/110: B3 dev 14/14, B3 staging 14/14 (AR+EN), B1 64/64 and B2 18/18 regression on dev |
| t4 Fix Critical/High (+ the two Mediums), retest, verify | backend-developer, qa-tester, TL | BUG-01/03/04 fixed and verified; staging redeployed, smoke 28/0/10 |

## 2. Documents

- Test cases: `docs/testing/b3-test-cases.md` (+ `b3-test-cases/01-api-cases.md`, `01b-api-cases-handover-rating.md`, `03-mobile-checklist.md`)
- Results: `docs/testing/b3-results.md` (§API, the "Retest after fixes (p6 M5 t4)" section, §Browser, §Bugs)
- Fix notes: `docs/build/p6-m5-fixes.md` (root cause, files, tests per bug)
- Smoke run: `docs/testing/smoke/2026-12-22-staging.md`
- Scripts and raw results (workspace, not repo): `projects/designer-service-requests/workspace/p6m5/` (tokens blanked)

## 3. Results

- **API:** 121 of 122 pass after the fixes. The one fail is B3-API-94 (BUG-05, Low). G2, G9 and G10 were re-run in full against the fixed build, with no regression.
- **P6M2-8:** confirmed. Exactly one `EXTRA_REVISIONS_GRANTED` row after a grant, and exactly one `RATING_COMMENT_HIDDEN` row after a hide. A repeated hide or a no-comment hide answers 409 and adds no row. The rows were read through `GET /api/v1/admin/audit-log`, because `claudelocal_admin` has no access to schema `app` (table `app.audit_log`).
- **Browser:** 110/110. B3 was not re-run after t4, because the fixes are API-only and the web reads `rated` only for the client.
- **Backend tests:** 131 unit, 6 architecture and 183 integration (3 new, one per bug), 0 failures.
- **Staging:** backup `dsr_staging-20261222-132242.dump`, then `deploy-api.ps1` (no migration, `/health/ready` 200), then smoke PASS 28 / FAIL 0 / SKIP 10.

## 4. Bugs

| Bug | Severity | Status |
|---|---|---|
| B3-BUG-03: parallel accept-delivery returned 500 | High | **fixed, verified**. A guard trigger's SQLSTATE 42501 is now treated as a lost race and mapped centrally to 409 `status_changed` for every action |
| B3-BUG-04: freelancer saw `rated: true` | Medium | **fixed, verified**. `rated` is computed for the client only; freelancers and admins get `false` (field kept, openapi unchanged) |
| B3-BUG-01: client could download a draft deliverable | Medium | **fixed, verified**. Client gets 404 until the round is no longer DRAFT |
| B3-BUG-02: rounds oldest first | Low | open → M6 (decide: case text or API order) |
| B3-BUG-05: batch hand-over approve ignores `Idempotency-Key` | Low | open → M6 |
| Flaky `e2e/b2-client.spec.ts:92` (timing in test) | test | open → M6 (`expect.poll`) |

No Critical, High or Medium bug is open.

## 5. Case texts to correct (M6)

- B3-API-11: an ask from DELIVERED returns 409, because the SRS allows asking only from IN_PROGRESS and REVISION.
- B3-API-36: a stale version returns `status_changed`.
- B3-API-65: the queue also lists PENDING_ACCEPTANCE.
- B3-API-116: a COMPLETED service returns `service_final`.

## 6. Open points

- **Dev API not restarted.** The old dev API on :5189 (old build) locks `src/api/.../bin/Debug`. The backend built and tested into `workspace/art`. The fixed build was run on **:5190** from `workspace/art` for the retest, and it has since been stopped (background time limit). Before the next dev work, stop the old :5189 `dotnet` process and run `pwsh scripts/dev.ps1`.
- QA data with prefix `qa-p6m5-` was added to dev. Add it to the go-live clean-up list.
- The mobile checklist B3-MOB-01..22 waits for the client's Mac.
