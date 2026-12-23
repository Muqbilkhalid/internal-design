# B3 results (p6 M5 t2b, part 1: API groups G1–G5)

- Date: 2026-12-22 · QA Tester
- Environment: dev API `http://localhost:5189` (already running, B3 endpoints present), PostgreSQL `dsr_dev`. Build: dev build of 2026-12-22 (p6 M1 backend + M2 `B3Guards` migration); no version string exposed.
- Data: prefix `qa-p6m5-` (users CLI, CLI2, FRL, FRL2, FRL3; projects `qa-p6m5 villa`). Admin = dev admin with MFA code from the dev outbox. No passwords stored.
- Scripts and raw results: `workspace/p6m5/` (`g1..g5b.mjs`, `res-*.json`, `summary.md`).
- Cases: [b3-test-cases/01-api-cases.md](b3-test-cases/01-api-cases.md).

**Totals G1–G5 (58 cases): 57 pass, 1 fail. G6–G10 (64 cases): 61 pass, 3 fail, 0 blocked.**

**After the retest of p6 M5 t4 (fixed build :5190): 121 of 122 API cases pass, 1 fail (B3-API-94, Low); open bugs: 2 Low (BUG-02, BUG-05); BUG-01/03/04 fixed and verified (see "Retest after fixes").**

Before the retest: **Totals, all 122 API cases: 118 pass, 4 fail, 0 blocked, 0 not run.** Bugs (5 open): 0 Critical, 1 High, 2 Medium, 2 Low (Tech Lead: severity scale is Critical/High/Medium/Low; B3-BUG-03 "Major" = High).

**P6M2-8 confirmed (both audit rows):** B3-API-54: exactly 1 `EXTRA_REVISIONS_GRANTED` row after one grant (total 10 → 11). B3-API-109/111: exactly 1 `RATING_COMMENT_HIDDEN` row after one hide-comment (`GET /admin/audit-log?action=RATING_COMMENT_HIDDEN`, table total 8 → 9; 1 row with `entityId` = the rating id, `entityType` RATING, `actorRole` ADMIN, reason stored, before `{commentHidden:false}`, after `{commentHidden:true}`). Repeating the hide (409 `already_hidden`) and hiding a rating with no comment (409 `no_comment`) added no row (total stayed 9). The audit row's `entityId` is the rating id, not the service id.

## API

### G1 ask / reply (T-11, T-12): 12 pass

| Case | Result | Note |
|---|---|---|
| B3-API-01..10, 12 | pass | ask → AWAITING_CLIENT, question in history reason, reply back to IN_PROGRESS, validation 400s, 409 codes as expected, replay with same key returns same answer and no second history row |
| B3-API-11 | pass (record) | Ask from DELIVERED is 409 `service_not_askable`; reply 409 `service_not_awaiting_client`. SRS T-11 allows only IN_PROGRESS and REVISION, so the case premise was wrong; the behaviour matches the SRS. Case text to be corrected. |

### G2 deliveries (T-13): 15 pass, 1 fail

| Case | Result | Note |
|---|---|---|
| B3-API-13, 14, 15, 17..25, 27, 28 | pass | link and file drafts (201), draft list empty for the client, delete draft 204, bad URLs 400, deliver without deliverable 400 `validation_failed`, deliver → DELIVERED with 3 revisions left, frozen after delivery (`deliverable_frozen`, `service_not_deliverable`, `service_not_in_progress`), other client 404 |
| B3-API-16 | **fail** | B3-BUG-01: the project's client gets 200 for `/files/{id}/url` and `/content` of a draft deliverable file |
| B3-API-26 | pass (record) | Unassigned freelancer: add 404, deliver 404; no data leaked |

### G3 implementation delivery, accept (T-13, T-16): 11 pass

| Case | Result | Note |
|---|---|---|
| B3-API-29..35, 37..39 | pass | I (admin-assigned, accepted) delivered, client accept → COMPLETED (actor CLIENT), repeat 409 `service_final`, not-delivered 409, admin and freelancer accept 403, project becomes COMPLETED, rounds stay readable, add/delete after completion 409 |
| B3-API-32 | pass (record) | No `canRate` field; the client gets action `rate` in `allowedActions` instead |
| B3-API-36 | pass (record) | Stale version → 409 `status_changed` (the platform code for every stale version, as in B2), not `version_conflict`. Case text to be corrected. |

### G4 revisions (T-14, T-15): 11 pass

| Case | Result | Note |
|---|---|---|
| B3-API-40, 42..48, 50 | pass | revision → REVISION, left 2/1/0, reason in history, FRL needsMyAction, 4 rounds, 4th request 409 `revision_limit_reached`, 403 for FRL/ADM, short/long reason 400, deliver in REVISION with nothing new 400; own earlier rounds readable (200) after the admin reassigned the service, writing refused |
| B3-API-41 | pass (record) | Round 2 listed, round 1 unchanged. Rounds come oldest first (see B3-BUG-02). |
| B3-API-49 | pass (record) | Deliver on a COMPLETED service → 409 `service_final` |

### G5 extra rounds, P6M2-8 part 1: 8 pass

| Case | Result | Note |
|---|---|---|
| B3-API-51..53, 55..58 | pass | limit 409, grant of 2 → 200 and 2 left, client can request again, count 0/6/-1 and bad reasons 400, count 1 and 5 accepted, client/freelancer 403, SUBMITTED service 409 `service_not_started`, anonymous 401 |
| B3-API-54 | pass | **P6M2-8 part 1 confirmed**: on a fresh service at the limit there were 0 `EXTRA_REVISIONS_GRANTED` rows before and exactly 1 after one grant (table total 10 → 11). Row: actorRole ADMIN, entityType `PROJECT_SERVICE`, reason stored, before `{revisionsAllowed:3}`, after `{revisionsAllowed:5}`. |

**Audit table:** `app.audit_log` (columns seen through the API: seq, occurredAt, actorType, actorUserId, actorRole, action, entityType, entityId, projectId, reason, before, after). Direct psql was refused (`claudelocal_admin` has no USAGE on schema `app` and cannot `SET ROLE dsr_app`), so the check used `GET /api/v1/admin/audit-log?action=…&entityId=…`. Note for M6: the DBA's dev role cannot read the app schema; the `RATING_COMMENT_HIDDEN` check in G9 uses the same API route.

### Retest after fixes (p6 M5 t4)

Fixed build on `http://localhost:5190` (fixes: `docs/build/p6-m5-fixes.md`). Fresh `qa-p6m5-` users (old state kept in `workspace/p6m5/before/`, old results `before/res-g*.json`). Regression: G2, G9, G10 in full, with G6, G7, G8 re-run first to build the fixtures G9/G10 need.

| Case | Before (:5189) | After (:5190) |
|---|---|---|
| B3-API-16 (BUG-01) | fail: client got 200 on `/files/{id}/url` of a draft deliverable | pass: 404 for the client while the round is a draft |
| B3-API-103 (BUG-04) | fail: freelancer saw `rated: true` | pass: `rated` false for the freelancer; no stars/comment anywhere |
| B3-API-96, 113 (client still sees it) | pass | pass: client `rated` true after rating, `rate` action gone |
| B3-API-122 (BUG-03) | fail: 200 + 500 `internal_error` (4 of 4) | pass: 200 + 409 `status_changed` (4 of 4), one COMPLETED history row |
| G2 (B3-API-13..28) | 15 pass, 1 fail | 16 pass |
| G9 (B3-API-95..113) | 18 pass, 1 fail | 19 pass; P6M2-8 again: 1 `RATING_COMMENT_HIDDEN` row (total 11 → 12) |
| G10 (B3-API-114..122) | 8 pass, 1 fail | 9 pass (116, 118..120 with the corrected steps of part 2) |
| G6, G7, G8 (fixtures, re-run) | 12 / 10 / 13 pass | 12 / 10 / 13 pass; same known results: B3-API-65 and 92 are harness artefacts of the script (re-checked by `g6b.mjs` and an anonymous call: pass), B3-API-94 still fails (BUG-05, open) |

**p6 M6 t2 update (2026-12-22): B3-API-21, 41 and 94 re-run against dev :5189 (script groups g1–g8 on fresh fixtures, data prefix `qa-p6m5-`): all three pass, so B3-BUG-02 and B3-BUG-05 are fixed and verified: 122 of 122 API cases pass, 0 open bugs. Case texts for B3-API-11, 21, 36, 41, 65 and 116 were corrected in `b3-test-cases/01-api-cases.md` and `01b-…`. Flaky `b2-client.spec.ts:92` now polls the API (`expect.poll`): full spec 10/10 twice. Web unit tests 228 passed (4 skipped), `npm run build` green.**

**Totals after the retest (before M6 t2), all 122 API cases: 121 pass, 1 fail (B3-API-94, BUG-05, Low), 0 blocked.** Open bugs: 0 Critical, 0 High, 0 Medium, 2 Low (BUG-02, BUG-05), both left for M6. BUG-01, -03 and -04 are fixed and verified.

## Bugs

| Id | Severity | Case | Status |
|---|---|---|---|
| B3-BUG-01 | Medium | B3-API-16 | **fixed, verified** (p6 M5 t4, build :5190) |
| B3-BUG-02 | Low | B3-API-21, 41 | **fixed, verified** (p6 M6 t2, dev :5189: rounds newest first, FR-66) |
| B3-BUG-03 | **High** | B3-API-122 | **fixed, verified** (4 of 4 runs: 200 + 409 `status_changed`) |
| B3-BUG-04 | Medium | B3-API-103 | **fixed, verified** (freelancer `rated` false, client true) |
| B3-BUG-05 | Low | B3-API-94 | **fixed, verified** (p6 M6 t2, dev :5189: same `Idempotency-Key` replays the answer, `Idempotent-Replayed`, 1 history row) |

### B3-BUG-03 (High): two parallel `accept-delivery` calls: the loser gets 500, not 409
- Steps: a DELIVERED service; as the client send two `POST /services/{S}/actions/accept-delivery` at the same moment with the same `version` and different `Idempotency-Key`s. Repeated 4 times on 4 services.
- Expected: one 200 and one 409 (`status_changed` / `service_final`), NFR concurrency.
- Actual: every time one 200 and one **500 `internal_error`**. Data stays correct (one COMPLETED history row, service COMPLETED), so the damage is a wrong error and a server error log. A double-tap in the web or mobile app can show "something went wrong" after a success. Likely the unique/concurrency exception of the loser is not mapped to 409. The same may apply to other actions (not tested).

### B3-BUG-04 (Medium): the freelancer's service JSON shows `rated: true`
- Steps: client rates a COMPLETED service; as the assigned freelancer `GET /services/{S}`.
- Expected (FR-41, BR rating is admin-only, decision "no rating notification for freelancers"): nothing about the rating, B3-API-103.
- Actual: no stars, comment or average anywhere, but `rated` is `true`, so the freelancer learns the client rated. (`GET /notifications` is 404: not built yet, B4.)
- Suggested fix: return `rated` false for freelancers (and admins if not needed) or drop it for them.

### B3-BUG-05 (Low): batch hand-over approval ignores `Idempotency-Key`
- Steps: `POST /client/handovers/approve` twice with the same `Idempotency-Key` and `{serviceIds:[S]}`.
- Expected (B3-API-94): the same answer replayed. Actual: first `approved 1`, second `approved 0, failed 1 (approval_not_pending)`. No extra history row, so no data harm. The controller does not run through the idempotency service as the single-service actions do.

### B3-BUG-01 (Medium): draft deliverable file is downloadable by the client
- Steps: FRL (assigned, IN_PROGRESS) uploads `qa-p6m5-probe.pdf` with purpose DELIVERABLE and attaches it with `POST /services/{S}/deliverables` (round stays DRAFT). As the project's client, call `GET /files/{fileId}/url`, `GET /files/{fileId}/content`, `GET /files/{fileId}`.
- Expected: 403 or 404 (drafts are private, FR-37). `GET /services/{S}/deliveries` already hides the draft.
- Actual: 200 on all three (the content downloads). Another client gets 404. Exposure is limited: the client needs the file id, which the API does not show for drafts (UUIDv7).
- Suggested fix: in the file access check, allow a DELIVERABLE file to the client only when its round is no longer DRAFT.

### B3-BUG-02 (Low): rounds listed oldest first
- Steps: after 2 delivered rounds, `GET /services/{S}/deliveries` as the client.
- Expected (case B3-API-21): newest first.
- Actual: round 1, then round 2. If oldest first is intended, correct the case and the web/mobile display check.

<!--G6-->
## G6–G10 (part 2)

### G6 release and auto offer (T-06, T-07): 12 pass, 0 fail, 0 blocked

| Case | Result | Note |
|---|---|---|
| B3-API-59 | pass |  |
| B3-API-60 | pass |  |
| B3-API-61 | pass |  |
| B3-API-62 | pass |  |
| B3-API-63 | pass |  |
| B3-API-64 | pass |  |
| B3-API-65 | pass | IX listed as SUBMITTED; I is not in the SUBMITTED (unassigned) list but is in the queue as PENDING_ACCEPTANCE (the queue holds offers too) |
| B3-API-66 | pass |  |
| B3-API-67 | pass |  |
| B3-API-68 | pass | admin cannot assign a waiting implementation (409), so no second offer is possible |
| B3-API-69 | pass |  |
| B3-API-70 | pass |  |

### G7 freelancer accepts / declines the hand-over (T-08): 10 pass, 0 fail, 0 blocked

| Case | Result | Note |
|---|---|---|
| B3-API-71 | pass |  |
| B3-API-72 | pass |  |
| B3-API-73 | pass | 409 code offer_not_pending |
| B3-API-74 | pass |  |
| B3-API-75 | pass |  |
| B3-API-76 | pass |  |
| B3-API-77 | pass |  |
| B3-API-78 | pass |  |
| B3-API-79 | pass |  |
| B3-API-80 | pass | 409 status_changed |

### G8 client approves / declines, batch (T-09, T-10): 13 pass, 1 fail, 0 blocked

| Case | Result | Note |
|---|---|---|
| B3-API-81 | pass |  |
| B3-API-82 | pass |  |
| B3-API-83 | pass |  |
| B3-API-84 | pass |  |
| B3-API-85 | pass |  |
| B3-API-86 | pass |  |
| B3-API-87 | pass |  |
| B3-API-88 | pass |  |
| B3-API-89 | pass |  |
| B3-API-90 | pass |  |
| B3-API-91 | pass |  |
| B3-API-92 | pass | FRL 403, ADM 403, anonymous 401 (first run sent a token by mistake, anonymous re-run: 401) |
| B3-API-93 | pass |  |
| B3-API-94 | fail | first 200 approved 1; second 200 approved 0 failed 1 code approval_not_pending; replay identical false; history rows 1 |

### G9 ratings, P6M2-8 part 2: 18 pass, 1 fail, 0 blocked

| Case | Result | Note |
|---|---|---|
| B3-API-100 | pass |  |
| B3-API-101 | pass |  |
| B3-API-102 | pass |  |
| B3-API-103 | fail | statuses 200/200/200/404; text or stars found false; rated flag seen by FRL true |
| B3-API-104 | pass |  |
| B3-API-105 | pass |  |
| B3-API-106 | pass |  |
| B3-API-107 | pass |  |
| B3-API-108 | pass |  |
| B3-API-109 | pass |  |
| B3-API-110 | pass |  |
| B3-API-111 | pass |  |
| B3-API-112 | pass |  |
| B3-API-113 | pass |  |
| B3-API-95 | pass |  |
| B3-API-96 | pass |  |
| B3-API-97 | pass |  |
| B3-API-98 | pass |  |
| B3-API-99 | pass |  |

### G10 history, 409s, authorization: 8 pass, 1 fail, 0 blocked

| Case | Result | Note |
|---|---|---|
| B3-API-114 | pass |  |
| B3-API-115 | pass |  |
| B3-API-116 | pass | ask/reply/deliver/request-revision/accept-delivery on a PENDING_CLIENT_APPROVAL service gave the expected codes (409 service_not_askable, service_not_awaiting_client, service_not_in_progress, service_not_delivered x2). approve/decline on an IN_PROGRESS service: approve-handover:409 approval_not_pending; decline-handover:409 appr |
| B3-API-117 | pass | 38 refusals checked; non-owner client/freelancer answers: 404/403. All as expected, status unchanged after each. |
| B3-API-118 | pass |  |
| B3-API-119 | pass |  |
| B3-API-120 | pass |  |
| B3-API-121 | pass |  |
| B3-API-122 | fail | 4 runs of two parallel accept-delivery with the same version: 200/500internal_error ; 200/500internal_error ; 200/500internal_error ; 200/500internal_error (expected one 200 and one 409; a 500 is B3-BUG-03). One COMPLETED history row each time (first run). |

<!--/G6-->

## Browser

Run 2026-12-22 with `npm run e2e:dev -- e2e/<spec> --reporter=list` (Chromium headless, dev web :5180, dev API :5189), one spec per command, projects ar and en. No spec or app code changed. No Playwright output committed.

### B3 flows — dev: 14 pass, 0 fail (7 flows x AR + EN)

| Spec | Test | AR | EN | Note |
|---|---|---|---|---|
| b3-client | Answer a question, review, ask for changes (revisions left shown), accept the design | pass | pass | |
| b3-client | Hand-over approval: one service, then a batch of two with one declined | pass | pass | |
| b3-client | Site hand-over accepted, then the client rates once | pass | pass | |
| b3-freelancer | Ask the client, add a file and a link, deliver, revision, deliver again, accepted | pass | pass | |
| b3-freelancer | Hand-over offer: accept leaves it waiting for the client; site hand-over with a photo | pass | pass | |
| b3-admin | Grant extra revision rounds: reason and count checked, grant audited | pass | pass | |
| b3-admin | Ratings list, hide a comment (reason checked), average in candidates | pass | pass | |

Counts per suite: b3-client 6/6, b3-freelancer 4/4, b3-admin 4/4. Matches the M3 reference (14/14).
New bugs from this part: none (B3-BUG-06 onwards unused).

### B3 flows — staging: 14 pass, 0 fail (7 flows x AR + EN)

Run 2026-12-22 with `npm run e2e:staging -- e2e/<spec> --reporter=list` (web :5301, API :5300), one spec per command; the admin password was set in memory by `scripts/e2e.mjs`, never written.

| Spec | Test | AR | EN | Note |
|---|---|---|---|---|
| b3-client | Answer a question, review, ask for changes, accept the design | pass | pass | |
| b3-client | Hand-over approval: one service, then a batch of two with one declined | pass | pass | |
| b3-client | Site hand-over accepted, then the client rates once | pass | pass | |
| b3-freelancer | Ask the client, file and link, deliver, revision, deliver again, accepted | pass | pass | |
| b3-freelancer | Hand-over offer accept; site hand-over with a photo | pass | pass | |
| b3-admin | Grant extra revision rounds: reason and count checked, audited | pass | pass | |
| b3-admin | Ratings list, hide a comment, average in candidates | pass | pass | |

Counts per suite: b3-client 6/6, b3-freelancer 4/4, b3-admin 4/4. New bugs: none.

### B1/B2 regression — dev: 82 pass, 0 fail (after one rerun)

Run 2026-12-22 with `npm run e2e:dev -- e2e/<spec> --reporter=dot`, one spec per command, both projects. Each spec has the same tests in AR and EN, so the AR/EN counts are half the spec total (the dot reporter doesn't split them; b2-client was re-run with the list reporter).

| Spec | AR pass/total | EN pass/total | Note |
|---|---|---|---|
| account | 7/7 | 7/7 | |
| mfa-resend | 1/1 | 1/1 | 2.2 min (waits for OTP resend timer) |
| session | 2/2 | 2/2 | |
| auth-links | 8/8 | 8/8 | |
| admin-freelancers | 7/7 | 7/7 | |
| admin-manage | 5/5 | 5/5 | |
| cross-cutting | 2/2 | 2/2 | |
| **B1 total** | **32/32** | **32/32** | 64 browser tests; the 128/128 reference also counts API checks |
| b2-client | 5/5 | 5/5 | EN failed once on the first run, passed on rerun, see below |
| b2-admin | 2/2 | 2/2 | |
| b2-freelancer | 2/2 | 2/2 | |
| **B2 total** | **9/9** | **9/9** | 18 tests, matches the 18/18 reference |

No "spec outdated" cases: B3 did not change any behaviour these specs check.

**Flaky first-run failure (not an app bug, no bug id):** `b2-client.spec.ts:92` "cancel a SUBMITTED service, then a design with a waiting implementation (linkedAction cancel)", EN, first run. The assertion at line 116 read the design's status through the API right after the UI showed "Cancelled" and got a status other than CANCELLED. The rerun passed (AR and EN), and AR passed both times. The likely cause is a timing race in the test: `.first()` matches the "Cancelled" text of the earlier cancelled service, so the check reads the API before the second cancel finishes. Classified as a test problem. Suggested fix for M6: wait for the API status with `expect.poll`. Trace from the first run: `src/web/test-results/b2-client-B2-client-b2clie-ecd5e-tation-linkedAction-cancel--en/trace.zip` (git-ignored, overwritten by the rerun).

New bugs from the regression: none (B3-BUG-06 onwards unused).

### Browser totals

Dev B3 14/14, staging B3 14/14, dev B1 64/64, dev B2 18/18: **110/110 pass** (one flaky test passed on rerun, see above). 0 app bugs from browser checks; no Critical or High open. The staging B1/B2 regression was not part of this task (not run).
