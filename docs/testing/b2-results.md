# B2 test results (p5 M5)

Date 2026-12-21/22 · QA Tester · results file for M5. Written in steps: this task (t3) fills **B2 API cases (dev)** and **Smoke (staging)**; the browser checks (t2) and the B1 regression are added by their tasks.
Cases: [b2-test-cases.md](b2-test-cases.md). Per-id table: [b2-results/01-api.md](b2-results/01-api.md).

## Summary

| Suite | Env | Pass | Fail | Blocked / not run | Total |
|---|---|---|---|---|---|
| B2 API cases (B2-API-01..130), after the re-test of 33 and 117 | dev :5189 | 122 | 3 (01, 81, 129) | 5 blocked | 130 |
| Smoke (`scripts/smoke.ps1`, run by the Tech Lead 2026-12-22) | staging :5300 | 25 | 0 | 10 skip | 35 |
| B2 browser checks (3 specs x AR + EN) | dev :5180 | 18 | 0 | 0 | 18 |
| B2 browser checks (3 specs x AR + EN), after the web redeploy | staging :5301 | 18 | 0 | 0 | 18 (first run 0/18: P5M5-6) |
| B1 regression, browser (32 cases x AR + EN) | dev :5180 | 64 | 0 | 0 | 64 |
| B1 regression, browser (32 cases x AR + EN) | staging :5301 | 63 | 1 (WEB-40 AR, intermittent, P5M5-7) | 0 | 64 |
| B2 mobile (B2-MOB-01..32) | client's Mac | not run (client) | | 32 not run | 32 |

Totals run by the QA Tester in this milestone: **API 122/130 pass, browser 163/164 pass** (B2 36/36, B1 127/128). No critical or high bug is open.

Bugs by severity (6 found in M5 before the re-run, plus 1 new):

| Severity | ID | Status |
|---|---|---|
| S2 major | P5M5-1 file DTO case | **fixed, re-tested pass** (dev) |
| S2 major | P5M5-2 parallel assign 500 | **fixed, re-tested pass** (dev) |
| S2 major | P5M5-6 staging web old build | **fixed by redeploy**, staging B2 18/18 and B1 63/64 |
| S4 minor | P5M5-3 draft history 404 | **fixed, re-tested pass** (staging, 2026-12-22, T4) |
| S4 minor | P5M5-4 `PATCH /me` language validation | **fixed, re-tested pass** (staging, T4) |
| S4 minor | P5M5-5 reassigned freelancer sees partial history | **decided (BR-27) and re-tested pass** (staging, T4) |
| S4 minor | P5M5-7 B1-WEB-40 duplicate catalog code on staging (test data) | **spec changed in T2, but the check now fails 0/3 in AR (and 0/1 in EN) for another reason: P5M6-1** |
| S3 minor | P5M6-1 web catalog form refuses 3-digit codes (`D-576`) that the API and the new spec use | **open** (see "T4 re-test on staging") |

Details in section "Bugs".

## B2 API cases (dev)

Run with Node scripts (`fetch`, one process, accounts created per run): clients `qa-p5m5-cli`, `qa-p5m5-cli2`, freelancers `frl` (Designer + Implementer), `frl2` (Designer), `frl3` (both), `frlx` (deactivated), `frli` (Implementer only), `frln` (one design service only), `frly`; admin `admin@dsr.local` with a random password set through `Platform.DbTool` and the e-mail code read from `%LOCALAPPDATA%\Platform\dev-outbox` (no password was printed or stored). Three full runs were made while the scripts were corrected (the data of every run has the `qa-p5m5-` prefix and stays for clean-up); the table shows the last full run (all 130 cases in one run). The first runs found script errors (stale `version` after submit, the catalog has no "design: None" implementation service, reused idempotency key with a changed version), no product bugs were hidden by them.

| Group | Cases | Result |
|---|---|---|
| Project drafts and update (01-10) | 10 | 9 pass, 1 fail (01: P5M5-3) |
| Submit (11-20) | 10 | 10 pass |
| Services, FR-27 (21-32) | 12 | 12 pass |
| Files and references (33-44) | 12 | 12 pass (33 with P5M5-1 noted) |
| Queue, candidates, lists (45-50) | 6 | 5 pass, 1 blocked (49) |
| Assign, accept, decline (51-66, 42, 115, 116) | 19 | 19 pass |
| Hold, resume (67-73) | 7 | 6 pass, 1 blocked (73: IT) |
| Reassign (74-82) | 9 | 8 pass, 1 fail (81: P5M5-5) |
| Cancel, unlink, project status (83-98) | 16 | 15 pass, 1 blocked (98: IT) |
| B3 refused, history, privacy, concurrency (99-118) | 20 | 17 pass, 1 fail (117: P5M5-2), 2 blocked (99 IT, 107) |
| Authorization matrix (119-126) | 8 | 8 pass |
| Validation, language (127-130) | 4 | 3 pass, 1 fail (129: P5M5-4) |

**Blocked cases (with reason):**
- B2-API-49: the 49 h reminder path could not be set; the QA psql role (`claudelocal_admin`) has no USAGE on schema `app` ("permission denied for schema app"). The fresh-offer part (`reminderDue` false) passed. IT (unit/integration evidence): `B2WorkflowUnitTests` (ReminderDue).
- B2-API-73, 98, 99: IT (unit/integration evidence), the states or the hand-over offer do not exist over HTTP before B3 (`B2WorkflowUnitTests`: `T17_hold_sets_resume_status...`, `Project_status_is_derived_from_services`, hand-over accept `transition_not_allowed`).
- B2-API-107: UPDATE/DELETE on `service_status_history` needs the application database role, whose password QA does not have. The same protection is probed by the smoke script (see below), so this stays open until the Tech Lead runs it.
- B2-API-125 (expired token part): no way to create an expired token over HTTP; garbled and deactivated-user tokens pass (401).

**Differences from the written cases (not bugs, the cases were adjusted by the observed rules):**
- B2-API-17/26: a client may edit an ACTIVE project and its SUBMITTED service **until the work starts** (FR-26); after the freelancer accepts, `PUT` answers 409 `project_edit_locked` (the project lock comes before `service_not_editable`).
- Service history is returned newest first; a client sees their own T-01 row without `actorName` (role CLIENT only), the admin sees "Platform Admin".
- A client cannot open a DRAFT service with `GET /services/{id}` (404); drafts are read through the project (`GET /projects/{id}`).
- After a reassign the client still sees the previous freelancer (who had accepted) on the old T-04 history row; the **new offered** freelancer is never shown (B2-API-111, 109, 55).
- The only implementation services in the catalog need or may use a design (I-01 and I-06 Required, others Optional); "I-svc-nd" in the cases was run with I-02 (Optional). The public catalog also holds old QA services (for example D-56 "QA P3M7"): clean-up before go-live.
- Unknown paths such as `/health` or `/healthz` answer **401** (the fallback authorization policy hides the 404). The real health routes `/health/live` and `/health/ready` answer 200 on dev (:5189) and staging (:5300); the web proxy `:5301/health/ready` also 200.

## T4 re-test on staging (p5 M6, 2026-12-22)

Staging :5300 / :5301 as deployed with the M6 fixes (not redeployed, not stopped). Data prefix `qa-p5m6-`. Scripts (outside the repo): `workspace/p5m6/retest.mjs`, `retest2.mjs`, `walk.mjs`.

| Item | Result |
|---|---|
| B2-API-01 (P5M5-3) client's own DRAFT history | **pass**: 200 `[]`. Admin on a draft and another client: 404 (as intended) |
| B2-API-81 (P5M5-5) reassigned freelancer, BR-27 | **pass**: the assigned freelancer sees 9 of the 12 rows the admin sees; rows of the other freelancer have `freelancerName`/`freelancerId` null; assignment rows only for the caller; with a second freelancer's decline: name, id and reason null, and the decline text and name do not appear anywhere in the JSON. Client view unchanged (5 rows, no names before accept) |
| B2-API-129 (P5M5-4) | **pass**: missing, `ar`, empty, `fr` give 400 `validation_failed` (`required` / `invalid`); `EN` and `EN` + `fullName` give 200 |
| B2 browser checks, staging | **18/18 pass** (client 10 in 36.6 s, admin 4 in 26.4 s, freelancer 4 in 19.9 s; AR and EN) |
| Timeline shows assignment rows (web) | **pass** (walk-through): the freelancer's timeline lists "Assigned to ..." rows (AR "عُيّنت إلى ..."); the client sees only status rows by design |
| B1-WEB-40 in AR, 3 times in a row | **FAIL 0/3** (also fails in EN, 1 run). New bug **P5M6-1** |

**P5M6-1 (S3 minor, web + test)**: `CatalogPages.tsx:13` and the code field accept only `^[DI]-\d{2}$` (the form shows the code field as invalid and the dialog stays open, "Type: —"), but the API rule is `^[DI]-[0-9]{2,3}$` (`CatalogModels.cs:45`) and the T2 spec now picks `D-100`..`D-999` (it failed with `D-576`: the new row never appears). Before T2 the check passed on dev and on staging in 3 of 6 runs, so the T2 change moved the failure from "duplicate code" to "3-digit code refused". Fix options for the Frontend developer: allow `\d{2,3}` in the web form (matches the API; there are only 91 two-digit codes per type left, many used by QA data), or make the spec choose a free 2-digit code `D-10`..`D-99`. Evidence: `src/web/test-results/admin-manage-...-ar/error-context.md` and screenshot (not committed). Not a blocker for the B2 demo.

Totals after T4: browser B2 18/18, B1 regression on staging 63/64 → **62/64 if the WEB-40 failures are counted per language** (AR 0/3 and EN 0/1 now fail; the other 31 AR and 31 EN cases were not re-run in T4).

## Smoke (staging)

**Result (added 2026-12-22):** the Tech Lead ran `scripts\smoke.ps1 -Environment staging` on 2026-12-22: **25 pass, 0 fail, 10 skip**. Run file: `docs\testing\smoke\2026-12-22-staging.md`. (Taken from the Tech Lead's report; the QA Tester did not run it.) Note: the smoke script does not open any B2 web page, so it did not show the stale web build (P5M5-6).

## B1 regression

The 32 B1 browser cases (B1-WEB-03 to 44, AR and EN, 64 tests) on each environment, run with `npm run e2e:all:dev` and `e2e:all:staging` (groups g1 to g7, 2026-12-22). Together 128 tests.

| Group (cases) | Dev AR | Dev EN | Staging AR | Staging EN |
|---|---|---|---|---|
| g1 auth links (8) | 8/8 | 8/8 | 8/8 | 8/8 |
| g2 MFA resend (1) | 1/1 | 1/1 | 1/1 | 1/1 |
| g3 session (2) | 2/2 | 2/2 | 2/2 | 2/2 |
| g4 account (7) | 7/7 | 7/7 | 7/7 | 7/7 |
| g5 admin freelancers (7) | 7/7 | 7/7 | 7/7 | 7/7 |
| g6 admin manage (5) | 5/5 | 5/5 | **4/5 (WEB-40)** | 5/5 |
| g7 cross-cutting (2) | 2/2 | 2/2 | 2/2 | 2/2 |
| **Total** | **32/32** | **32/32** | **31/32** | **32/32** |

**127 of 128 pass.** Dev 64/64, staging 63/64.
- Only failure: **B1-WEB-40 (admin catalog) in AR on staging**. In the full run it failed once. I re-ran the group alone and it passed (5/5). Then I ran the case 3 times and it failed 2 of 3 (the first re-run, 1 of 3). Cause: **test drift from accumulated staging data, a test issue, not a product bug and not from B2** (P5M5-7, S4). No B1 behaviour regressed from the B2 changes.
- The B2 specs were run before the B1 groups, so B1 passed on top of the B2 data.

## Smoke (staging): notes from the first step

Earlier note: the QA runs can not start `pwsh` (the tool refuses a nested PowerShell process and the script call needs approval). Nothing was run, so the result is "not run", not pass.

Command for the Tech Lead (staging API :5300 and web :5301 were up when checked: `/health/live` and `/health/ready` 200 on :5300, web 200 on :5301):

```
pwsh scripts/smoke.ps1 -Environment staging
```

The script writes `docs/testing/smoke/<date>-staging.md`. The task asked for `docs/testing/smoke/2026-12-21-staging-p5m5.md`: rename the output (the script has no file-name parameter) or pass `-LogDir` with a folder. Expected from p5 M1: PASS 25, FAIL 0, SKIP 10. Health used by smoke: SMK-01 `/health/live`, SMK-02 `/health/ready`, SMK-03 `<web>/health/ready` (so the 401 on `/health` is not a smoke problem; see the note above, P5M5 observation O-1).
When the run is done, please add pass/fail here and tell the QA Tester: B2-API-107 is then covered by its `service_status_history` probe.

## B2 browser checks

Playwright, Chromium headless, one spec per command, 2026-12-22. Dev: `npm run e2e:b2:client|admin|freelancer` (web :5180, API :5189). Staging: `node scripts/e2e.mjs staging <spec>` (web :5301, API :5300). Each flow runs in AR (RTL) and EN. No test code was changed. Test data is named `qa-p5m3-*` / `QA P5M3 ...` by the specs themselves (written in M3), plus the `qa-p5m5-` accounts of the API runs.

| Flow (spec) | Dev AR | Dev EN | Staging AR | Staging EN |
|---|---|---|---|---|
| Client: wizard, draft with upload, save, reopen, submit | pass | pass | pass | pass |
| Client: list, project, service page, timeline, offered freelancer hidden | pass | pass | pass | pass |
| Client: add a service to an ACTIVE project | pass | pass | pass | pass |
| Client: cancel SUBMITTED service, then design with waiting implementation (`linkedAction` cancel) | pass | pass | pass | pass |
| Client: 409 on a stale page shows the conflict text and reloads | pass | pass | pass | pass |
| Admin: queue, candidates, assign, reassign, hold, resume | pass | pass | pass | pass |
| Admin: cancel design with waiting implementation (unlink) and unlink-design | pass | pass | pass | pass |
| Freelancer: offers, offer detail, decline with reason, accept, My work, Projects | pass | pass | pass | pass |
| Freelancer: 409 accepting an offer reassigned meanwhile | pass | pass | pass | pass |

Counts: **dev 18/18 pass** (client 10, admin 4, freelancer 4); **staging 18/18 pass** on the second run (2026-12-22, after the web redeploy; client 37 s, admin 26 s, freelancer 21 s). The first staging run, before the redeploy, was 0/18 (P5M5-6, now fixed by the redeploy). Cause of that first run, for the record: client specs time out waiting for the wizard field (`getByLabel('عنوان المشروع *')`), the page snapshot is the B1 client home "under construction"; admin specs time out on the queue search box; freelancer specs find no offer rows. Screenshots and traces are in `src/web/test-results/` (left in place, not committed).

## Bugs

Severity (test-plan/03): S1 blocker/critical, **S2 major (high)**, S3 minor, S4 trivial/cosmetic.

| ID | Sev | Case | Title |
|---|---|---|---|
| P5M5-1 | S2 | B2-API-33 | File DTO returns `scanStatus` and `purpose` in lower case; mobile expects upper case. **Fixed, re-tested pass (dev, 2026-12-22): 201 `CLEAN` / `PROJECT_REFERENCE`** |
| P5M5-2 | S2 | B2-API-117 | Two parallel admin `assign` calls: one answers 500 `internal_error`. **Fixed, re-tested pass (dev, 2026-12-22): 200 + 409 `status_changed`, 1 assignment row** |
| P5M5-6 | S2 | B2 web, staging | Staging web (:5301) served the B1 build: B2 pages missing, 18/18 B2 browser checks failed. **Fixed by redeploy (Tech Lead, 2026-12-22); re-run staging B2 18/18 pass** |
| P5M5-7 | S4 | B1-WEB-40 (AR, staging) | Catalog check fails intermittently (3 of 6 runs of the AR case on staging; passed in EN and on dev). Cause: test data collision, see below. Open, test issue |
| P5M5-3 | S4 | B2-API-01 | History of a DRAFT project answers 404, not an empty list |
| P5M5-4 | S4 | B2-API-129 | `PATCH /me` accepts a missing `preferredLanguage` and a lower-case value |
| P5M5-5 | S4 | B2-API-81 | A reassigned-to freelancer sees only part of the service history (question, BR-27) |

**P5M5-1 (S2, major)**: `POST /files` answers `{"purpose":"project_reference","scanStatus":"clean"}`; `docs/api/openapi.json` and the mobile constants (`src/mobile/lib/features/projects/data/project_models.dart`: `ScanStatuses.clean = 'CLEAN'`, `isClean => scanStatus == ScanStatuses.clean`) use upper case.
- Steps: sign in as a client, `POST /files` multipart (`file` PNG, `purpose` `PROJECT_REFERENCE`).
- Expected: `scanStatus` `CLEAN`, `purpose` `PROJECT_REFERENCE` (as openapi and the M4 notes). Actual: lower case (201 otherwise).
- Impact: the mobile app (code only, never run) will treat every upload as not clean, so references and own-design files would fail on the phone; the web app is not affected (its upload checks passed). Suspected area: file DTO mapping in `Platform.Modules.Projects`/files (enum `ToString().ToLower()`). Fix either side: API upper case or the Dart check case-insensitive (the T2 note says other enums were fixed case-insensitive with `sameCode`; `ScanStatuses` was not).

**P5M5-2 (S2, major)**: concurrent assign.
- Steps: a SUBMITTED service; read its `version`; send two `POST /services/{id}/actions/assign` at once with that version (two freelancers, or the same one, different `Idempotency-Key`).
- Expected: one 200, the other 409 (`status_changed` or `service_not_submitted`). Actual: one 200 and one **500** `internal_error`, 7 of 7 runs. The state stays consistent (one assignment), so the loser is only reported badly.
- The 500 body in dev contains the exception text (`DbUpdateException ... Npgsql.PostgresException`) in `detail`: check that production hides it (B2-API-127 passed for malformed requests, but this path is different). Suspected area: assign handler saves without catching the unique/xmin violation on the open assignment (`service_assignments`); map it to 409. The same may apply to other actions (the cancel + assign race in B2-API-118 gave a clean 409).

**P5M5-6 (S2, major, deployment, not a code bug)**: on staging :5301 `/client/projects/new` shows the B1 placeholder "الصفحة الرئيسية للعميل — هذه الصفحة قيد الإنشاء" (client home, under construction), the admin queue has no search box and the freelancer offers list shows no rows. The same specs pass 18/18 on dev, and the staging API has the B2 endpoints (seed data is created through it), so only the web build is old. Evidence: `test-results/` screenshots and traces (not committed). Fix: `pwsh scripts/deploy-web.ps1 -Environment staging` (Tech Lead), then re-run the three staging specs. I could not read the staging web folder (outside my allowed paths) to check the build date, so the cause is inferred from the page.

**P5M5-7 (S4, test issue, not a product bug)**: `e2e/admin-manage.spec.ts` line 81 picks the catalog code `D-(50 + RUN_NUM % 49)`. The staging catalog keeps the codes of earlier runs (codes are fixed once created), so when the number repeats, "create" is refused as a duplicate, the dialog stays open and covers the list; the next click (`D-65` row, "Edit") times out with "div.fixed.inset-0 intercepts pointer events". The page behaved correctly (duplicate refused). I inferred the collision from the trace and the error; I did not open the dialog text. Not caused by B2. Fix for M6/Tech Lead: take the code from a counter that skips used codes, or from the API's list. I did not change the spec (not a selector fix). The 2 of 3 failures of the repeat run used the same mechanism; the QA data on staging (`QA P3M7 *` entries) is part of go-live clean-up.

**P5M5-3 (S4)**: `GET /projects/{id}/history` for a draft: 404 `not_found` (the contract says a draft writes no history; a client may expect an empty list). Fix the case text or return `[]`.

**P5M5-4 (S4)**: `PATCH /me` with `{fullName}` only returns 200 although `preferredLanguage` is required in openapi; `preferredLanguage` `ar` (lower case) is accepted and stored as `AR`. FR, empty and unknown values are refused correctly (400).

**P5M5-5 (S4, question for the PM)**: the freelancer who gets a service by reassign sees 2 history rows (the rows since the offer), the admin sees 8. BR-27 says "history stays with the service" and "the new freelancer sees the previous deliverables"; decide whether the new freelancer should see the earlier status rows. Not a failure if the rows are meant to be hidden.

**Not bugs but worth a line:** error titles are English for every `Accept-Language` (B2-API-130); old QA catalog entries are public (D-56...).

## Files and clean-up

- Run scripts (outside the repo): `workspace/p5m5/*.mjs`, results in `workspace/p5m5/results.json`.
- Test data of the runs (`qa-p5m5-*` users, projects, services, files) stays in `dsr_dev` for the end-of-M5 clean-up; nothing was created on staging.
