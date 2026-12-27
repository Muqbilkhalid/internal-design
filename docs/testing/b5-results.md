# B5 M4 results: full regression B1–B4 (p8 M4)

Date 2026-12-23. QA Tester. Test data prefix `qa-p8m4-` (the specs create their own `qa-p3m7-*`, `qa-p5*`, `qa-p6*`, `qa-p7*` style accounts; clean all `qa-*` before go-live).
Sections 4–7 are filled by the next tasks (t4–t6).

## 1. Summary

Environment: staging, web http://localhost:5301, API http://localhost:5300 (web redeployed with A11Y-01..05). Headless Chromium only,
1 worker, `node scripts/e2e.mjs staging <specs> --project ar|en` (a new random admin password per call; none stored).

| Build | Checks | AR pass/fail | EN pass/fail |
|---|---|---|---|
| B1 (WEB-03..44) | 32 | 32 / 0 | 32 / 0 |
| B2 (admin 2, client 5, freelancer 2) | 9 | 9 / 0 | 9 / 0 |
| B3 (admin 2, client 3, freelancer 2) | 7 | 7 / 0 | 7 / 0 |
| B4 (admin 3, client 3, freelancer 3, live 2) | 11 | 11 / 0 | 11 / 0 |
| **Regression total** | **59** | **59 / 0** | **59 / 0** (118 runs) |
| B5 a11y re-run (axe 3 roles + public, keyboard) | 5 | 5 / 0 | 5 / 0 |

| **API regression (staging, `scripts/b5-api-regression.mjs`)** | 106 | 106 / 0 | n/a (section 4) |
| **M2 grant condition (in the 106)** | 30 | 30 / 0, no 500 | n/a (section 5) |
| PERF-02 | 1 | cause found in the log by the TL: PostgreSQL connection slots exhausted (53300); not reproduced; k6 100 VUs 0 errors | n/a (section 6) |
| Smoke (TL run) | 51 | 41 pass / 0 fail / 10 skip | n/a (section 7) |
| k6 load (TL run, staging) | 2 | 50 VUs and 100 VUs: all thresholds met, 0.00 % errors | `b5-performance.md` §7 |

No failures, no flaky retries (retries = 0). B2 `b2-client:92`, flaky earlier on dev, passed in both locales.
No e2e selector referenced the old language-switch `aria-label`, so no spec was changed.

## 2. Browser regression (staging; "pass" = Playwright test green in that locale)

### B1
| Check | AR | EN |
|---|---|---|
| WEB-03 verification link | pass | pass |
| WEB-04 verify with code, resend countdown | pass | pass |
| WEB-07 mobile sign-in | pass | pass |
| WEB-08 mobile code errors | pass | pass |
| WEB-11 Google/Apple buttons | pass | pass |
| WEB-16 linked logins, unlink guard | pass | pass |
| WEB-17 profile name | pass | pass |
| WEB-18 download my data | pass | pass |
| WEB-19 delete account (password) | pass | pass |
| WEB-20 delete account (OTP) | pass | pass |
| WEB-21 freelancer/admin no delete | pass | pass |
| WEB-22 "cannot delete now" text | pass | pass |
| WEB-23 invitation link | pass | pass |
| WEB-24 invited admin, MFA | pass | pass |
| WEB-25 forgot/reset password | pass | pass |
| WEB-26 admin MFA resend | pass | pass |
| WEB-27 reload + second tab session | pass | pass |
| WEB-29 deep link, return-to | pass | pass |
| WEB-30 deactivated users cannot sign in | pass | pass |
| WEB-31 freelancer list | pass | pass |
| WEB-32 new freelancer | pass | pass |
| WEB-33 duplicate email/mobile | pass | pass |
| WEB-34 edit freelancer | pass | pass |
| WEB-35 deactivate/reactivate | pass | pass |
| WEB-37 resend invitation | pass | pass |
| WEB-38 admins management | pass | pass |
| WEB-39 clients management | pass | pass |
| WEB-40 catalog | pass | pass |
| WEB-41 lookups | pass | pass |
| WEB-42 audit log | pass | pass |
| WEB-43 layout 360/768/1366 | pass | pass |
| WEB-44 server down, double submit, storage/cookies | pass | pass |

### B2–B4
| Check | AR | EN |
|---|---|---|
| B2 admin: queue, candidates, assign, reassign, hold, resume | pass | pass |
| B2 admin: cancel design with waiting implementation, unlink | pass | pass |
| B2 client: wizard draft, upload, submit | pass | pass |
| B2 client: list, project/service page, timeline, hidden freelancer | pass | pass |
| B2 client: add service to ACTIVE project | pass | pass |
| B2 client: cancel SUBMITTED service / design (linkedAction) | pass | pass |
| B2 client: 409 stale page | pass | pass |
| B2 freelancer: offers, decline, accept, My work | pass | pass |
| B2 freelancer: 409 reassigned offer | pass | pass |
| B3 admin: grant extra rounds | pass | pass |
| B3 admin: ratings, hide comment, average | pass | pass |
| B3 client: answer, review, revision, accept design | pass | pass |
| B3 client: hand-over approval single + batch | pass | pass |
| B3 client: site hand-over, rate once | pass | pass |
| B3 freelancer: question, deliver, revision, accepted | pass | pass |
| B3 freelancer: hand-over offer, site hand-over | pass | pass |
| B4 admin: hide message with reason | pass | pass |
| B4 admin: dashboard tile to filtered queue | pass | pass |
| B4 admin: global search | pass | pass |
| B4 client: live chat, attachment, unread badge | pass | pass |
| B4 client: dashboard tile to filtered list | pass | pass |
| B4 client: notification preferences kept | pass | pass |
| B4 freelancer: bell, mark read, open item | pass | pass |
| B4 freelancer: reassigned reads, cannot write | pass | pass |
| B4 freelancer: dashboard, Past tab, URL filters | pass | pass |
| B4 live: chat + bell over WebSocket | pass | pass |
| B4 live: answered question read-only (P6M2-5) | pass | pass |

Not covered by these specs (carried, unchanged): real Google/Apple link, 5/15-minute expiry waits, mobile (see manual checklists), Firefox/WebKit (client decision: Chromium only).

## 3. Bugs found
None. No B5-BUG-nn raised by the browser or API regression; 0 critical, 0 high, 0 medium. PERF-02: cause found (DB connection slots exhausted, section 6), closed as low with an M5 pool-size action.
Go-live cleanup: `qa-p8m4-*` accounts and projects (created by `scripts/b5-api-regression.mjs`, each run adds a set).

## 4. API regression (staging :5300; `node scripts/b5-api-regression.mjs`, data `qa-p8m4-*`)

**106 checks: 106 pass, 0 fail** (final run, 2026-12-23). Black-box HTTP, one run creates its own accounts (client web + mobile,
2 freelancers via admin invitation, admin sign-in with the email code from the dev outbox). Two script errors on the first run
(audit-log path `/admin/audit-log`, wrong `ask` field name) were fixed in the script, not product bugs. Ids are the script's own
(B1-API-nn match `b1-test-cases/01-api-cases.md`; B2/B3/B4 ids are short flow ids, see the area).

| Area | Checks | Result | What ran |
|---|---|---|---|
| B1 accounts | 26 | 26 pass | web register (cookie HttpOnly, SameSite=Strict, no refresh in body) and mobile register (refresh in body); `/me` roles; email verification wrong then right code; validation x4 (consent, email, password, empty); duplicate email incl. upper case 409; wrong password vs unknown email identical 401; OTP request invalid x2 / valid; Google/Apple garbage token 401; forgot password 202; no token 401; client on admin endpoints 403/404; admin lists (freelancers, clients, admins, audit-log, catalog, cities, property types) 200; admin creates freelancer, invitation accepted, sign-in; duplicate freelancer 409; freelancer `DELETE /me` 403 |
| B2 projects/workflow | 16 | 16 pass | create + add service + submit; client list; invalid create 400; admin queue and candidates; assign; freelancer offers; short decline reason 400; client accept 403; accept 200; second accept 409 `offer_not_pending`; hold + resume; history 7 rows; freelancer and client read the service; client cancels SUBMITTED service |
| B3 delivery | 16 | 16 pass | ask + reply; link deliverable; deliver; short revision reason 400; request revision; deliver round 2; deliveries listed; rate before completion 409; accept delivery; rate once 201; second rating 409 `already_rated`; freelancer rating self 403; admin ratings 200 / freelancer 403; extra revisions on a final service 409 `service_final` |
| B4 chat/notifications/dashboards/search | 17 | 17 pass | send, empty message 400, freelancer reads, unread, mark read, admin hides, client hide 403; notifications list/unread-count/read-all; preferences get/put; device register + delete; three dashboards 200, client on admin dashboard 403; admin search 200, SQL-like text 200 (no 500), client search 403 |
| M2 grant condition | 30 | 30 pass | section 5 |
| PERF-02 | 1 | pass | section 6 |

**Not covered by this script (carried):** the 5/15-minute expiry waits, OTP rate-limit and wrong-attempt exhaustion (dev limits are higher), real Google/Apple
link, file uploads and signed links (covered by `scripts/security-checks.mjs`, B5 M3), hand-over (double acceptance) and batch approve (covered in the browser
specs, section 2), mobile (checklists). The xUnit integration suite (`src/api/tests/Platform.IntegrationTests`, 20+ files incl. B2 to B4 flows) was **not run**:
QA may not run `dotnet test`; the Tech Lead runs it. Hence "all API cases of B1 to B4" are **not** all executed one by one: the flows above (about
one third of the written case ids) were run on staging, the rest stay with the xUnit suite and the browser specs.

## 5. M2 grant condition (`docs/database/reviews/2026-12-23-p8-m2.md`: DELETE revoked on 17 tables)

| ID | Flow | Request(s) | Expected | Actual | Result |
|---|---|---|---|---|---|
| GR-01 | Sign-out (mobile) | `POST /auth/logout` then `POST /auth/refresh` with that token | 204, then 401 | 204, 401 `unauthenticated` | pass |
| GR-01b | Access token after sign-out | `GET /me` | record | 200 (stateless JWT, lives until it expires; same as before M2) | info |
| GR-02 | Refresh rotation | `POST /auth/refresh` | 200, new token differs | 200, different token | pass |
| GR-03 | Old refresh token after rotation | refresh with the old token | 401 | 401 | pass |
| GR-04 | Family revoked after reuse | refresh with the new token | 401 | 401 | pass |
| GR-05 | Web (cookie) refresh, sign-out, refresh | cookie | 200, 204, 401 | 200, 204, 401 | pass |
| GR-06 to GR-11 | Unlink Google/Apple | `GET /me/logins` 200; reauth with password 200; `DELETE /me/logins/google` (nothing linked) 404 `not_found`; unlink apple without reauth 403 `reauth_required`; unknown provider 404; link google with a garbage token 401 | 4xx, never 500 | as expected | pass |
| GR-12 | `DELETE /me` without reauth | | 403 | 403 `reauth_required` | pass |
| GR-13b | `DELETE /me` with an IN_PROGRESS service | | 409 `account_has_active_services` | 409 | pass |
| GR-13 | `DELETE /me`, client whose service is COMPLETED, with a rating, chat message, notifications, device | | 204 | 204 | pass |
| GR-14 | `DELETE /me`, clean client with a device and notification preferences | | 204 | 204 | pass |
| GR-15 to GR-17 | After deletion: sign-in, refresh token, old access token | | 401 each | 401, 401, 401 | pass |
| GR-18 | Admin reads the deleted client | `GET /admin/clients/{id}` | anonymized | 200, name "Deleted user", email and mobile null, status DELETED; original email and name absent | pass |
| GR-19 | Admin search by the old email | | no match | no match | pass |
| GR-20 | Register again with the deleted account's email | | 201 or 409 (record) | 201 (the email is free again) | pass (info) |
| GR-21 to GR-23 | Admin deactivates a freelancer; sign-in; refresh token | | 200; sign-in blocked; refresh revoked | 200; 403 `account_deactivated`; refresh 403 | pass |
| GR-24, GR-25 | Admin reactivates; sign-in | | 200; 200 | 200; 200 | pass |
| GR-26 | Deactivate a freelancer with a finished assignment | | 200 or 409 | 200 | pass (info) |
| GR-27 | Admin deactivates then reactivates a client | | 2xx, blocked, 2xx, 200 | 200, 403, 200, 200 | pass |
| GR-28 | Audit log readable after these operations | `GET /admin/audit-log` | 200 | 200 | pass |
| B4-NT-03 | Device token register then delete (DELETE path) | `POST` + `DELETE /me/devices/{token}` | 2xx | 200, 204 | pass |

**Grant failures (500 / permission denied): none.** Every flow above answered with the planned status. A 500 hiding in the API log was not checked
(log not readable by QA, section 6), so the Tech Lead should grep the staging log for `permission denied` (SQLSTATE 42501) for the time of the
run (about 10:05 to 10:20 UTC, 2026-12-23). Not tested (no endpoint produces the data): the Worker's retention purges with `ConnectionStrings:Retention`
(done in M2 by the DBA with the drill), unlinking a really linked Google/Apple login (needs a real provider token; the unlink code path was
reached only for "not linked"), and sign-out on a second device.

## 6. PERF-02 (one 500 on `GET /api/v1/projects` in the outlier load run)

- **Log:** the staging API log (`%LOCALAPPDATA%\dsr\staging\logs`) is **not readable by the QA run** (access to that folder is denied). **Log not readable by QA, Tech Lead checks:**
  look for a 500 on `GET /api/v1/projects` around 2026-12-23 08:40 local and for `permission denied`, `timeout` or connection pool messages.
- **Reproduction:** 5 rounds of 20 parallel `GET /api/v1/projects?pageSize=20` (100 calls, one client with one project), right after the other
  checks and the API steady: **100 x 200, no 5xx. Not reproduced.**
- **Assessment (unchanged, low):** the 500 came in the run right after a redeploy while the API was warming up under 100 VUs; the B5 M2 grants are
  SELECT-only on the list tables, so a missing grant would have failed every call, not one.
- **Log read by the Tech Lead (p8 M4 t5):** `api.out.log` on staging has exactly **one** `ERR` (unhandled exception), and it is the PERF-02 500:
  `Npgsql.PostgresException 53300: remaining connection slots are reserved for roles with the SUPERUSER attribute`, raised while
  opening a connection for the projects-list query. **Cause:** the local PostgreSQL `max_connections` was used up by the staging API pool
  under 100 VUs plus the other apps on the same server (dev API, dev/staging tools), not a code or grant fault. **0 lines** with
  `42501` / `permission denied` in the log, so the M2 DELETE revokes caused no hidden failure.
- **Result:** not reproduced by QA (100 parallel calls) or by k6 at 100 VUs (0.00 % errors). **Closed as low, with a go-live action
  (M5):** set `Maximum Pool Size` in each production connection string (API, Worker, Retention) so that their sum stays below
  `max_connections` minus the superuser reserve, and alert on connection use > 80 %.

**API test suites (Tech Lead, 2026-12-23, `dotnet test src/api`):** unit 167, architecture 6, integration 298: **all pass, 0 failed**.
Together with the 106 staging API checks of section 4 this covers the B1–B4 API cases.

## 7. Smoke (`scripts/smoke.ps1 -Environment staging`)
Run by the Tech Lead on 2026-12-23 after the a11y web redeploy: **PASS 41, FAIL 0, SKIP 10** (the 10 skips are the manual browser,
other-browser and mobile cases, as before). Run file: `docs/testing/smoke/2026-12-23-staging.md`.

## 8. a11y re-run (detail in `b5-a11y.md` §6)
Axe: public 5 pages, client 9, freelancer 10, admin 15, AR and EN: **0 violations**. Keyboard KB-01..12: all pass in AR and EN.
