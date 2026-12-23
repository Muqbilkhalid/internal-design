# p5 M3 verification: Web B2 (project wizard, admin queue, freelancer offers, timelines)

Task T5. Date 2026-12-21. Author: Frontend Web Developer.

**Verdict (updated by the Tech Lead, 2026-12-21): build, unit tests and all live checks pass.** The first T5 run could not reach
the dev API or Vite. The Tech Lead then ran the three B2 specs against dev API `:5189` + Vite `:5180`: **18/18 Playwright tests pass**
(9 flows x `ar` + `en`), after 1 product fix and 2 test fixes (§4). Review: `docs/architecture/reviews/2026-12-21-p5-m3.md`.

## 1. Screens built (routes per role)

| Role | Route | Screen | Task |
|---|---|---|---|
| Client | `/client/projects` | Projects list (tabs, search, continue/delete draft) | T1 |
| Client | `/client/projects/new`, `/client/projects/:id/wizard/1..7` | Wizard: property, spaces, needs, budget, references (upload), services, review/submit | T1 |
| Client | `/client/projects/:id` | Project page: services, details, references, project history, add service | T2 |
| Client | `/client/projects/:id/services/:sid` | Service page: status, freelancer card (name hidden while PENDING_ACCEPTANCE), history, cancel | T2 |
| Admin | `/admin/queue` | Service queue (status, 48 h flag, search, paging) | T3 |
| Admin | `/admin/services/:sid` | Service detail, candidates, assign / reassign / hold / resume / cancel / unlink-design | T3 |
| Freelancer | `/freelancer/offers`, `/freelancer/offers/:sid` | Offers list; offer detail with brief, accept, decline (reason) | T4 |
| Freelancer | `/freelancer/work`, `/freelancer/work/:sid` | My work (tabs), read-only service | T4 |
| Freelancer | `/freelancer/projects`, `/freelancer/projects/:pid` | Assigned projects, brief, my services, history | T4 |

AR (RTL) and EN locale groups: `b2`, `detail`, `queue`, `freelancer`. Details per task: `docs/build/p5-m3-notes.md`.

## 2. Build and unit tests (run 2026-12-21)

| Command | Result |
|---|---|
| `npm run typecheck` | pass |
| `npm run lint` | pass |
| `npm run build` | pass |
| `npm test` | **172 passed, 4 skipped** after the Tech Lead's fixes (was 171 + 4; +1 test for 404). Skipped = the existing live sign-in tests. Runs with `maxWorkers: 2` (see §4) |
| API types | `docs/api/openapi.json` copied to `src/web/openapi.json`, `npm run api:gen`, typecheck clean. The stray `src/web/src/src/` folder was already gone |
| `npx tsc -p e2e/tsconfig.json`, `npx eslint e2e` | pass (new specs) |

New unit tests in M3: projects-shared 13, projects-wizard 10, projects-list 5, projects-detail 16, admin-queue 21, freelancer 17 = 82 (plus the helper change).
Earlier note (T2): under a full parallel run 2-3 older tests can time out when the machine is busy; they pass alone. Not seen in this run.

## 3. Live checks (dev API, AR and EN)

Run 2026-12-21 by the Tech Lead: client 10/10, admin 4/4, freelancer 4/4 (18/18). Specs: `src/web/e2e/b2-support.ts` (helpers: all locale groups merged, API seeding with `qa-p5m3-` accounts,
idempotency keys), `b2-client.spec.ts`, `b2-admin.spec.ts`, `b2-freelancer.spec.ts`. Scripts: `npm run e2e:b2:client`, `e2e:b2:admin`,
`e2e:b2:freelancer` (each runs `scripts/e2e.mjs dev <spec>`: it sets a random admin password through the DbTool, never prints or stores it;
the admin MFA code is read from `%LOCALAPPDATA%\Platform\dev-outbox`). Run one spec at a time (limit 2 min per command by default; each spec has its own timeout).

| # | Flow | What the spec asserts | AR | EN |
|---|---|---|---|---|
| 1 | Client wizard: draft, upload (PNG), save and exit, reopen, finish, submit | draft in list, upload shown, project ACTIVE | pass | pass |
| 2 | Client list, project page, service page, timeline | rows, status badges, history headings | pass | pass |
| 3 | Client add a service to the ACTIVE project | dialog, 2 services after reload | pass | pass |
| 4 | Client cancel SUBMITTED (9 chars refused), then cancel a design with a waiting implementation (`linkedAction: cancel`) | both CANCELLED in the API | pass | pass |
| 5 | Admin queue, service detail, candidates | row found by reference, both candidates listed | pass | pass |
| 6 | Admin assign, reassign (9 chars refused), hold, resume | statuses on the page and in the API | pass | pass |
| 7 | Admin cancel with "unlink them" and unlink-design | implementation back to SUBMITTED | pass | pass |
| 8 | Freelancer offers list, offer detail, decline (9 chars refused), accept another, My work, Projects; `GET /projects/{id}` is 200 for an offered freelancer | rows, redirect, IN_PROGRESS | pass | pass |
| 9 | Privacy: while PENDING_ACCEPTANCE the client's project page, service page, history API and service API do not contain the offered name (asserted on page text and on JSON) | name absent | pass | pass |
| 10 | Errors: stale page cancel by the client (flow 4 file), accept after reassign (freelancer file); each also checks a 409 from an old `version` through the API | 409 / dialog closes / state consistent | pass | pass |

First run failures, all fixed and re-run: admin flows 5-6 (queue search by title: the API searches references only, spec now searches by reference and the hint was corrected); freelancer flow 8 (Projects link selector, test only); freelancer flow 10 (404 after a reassign left the accept dialog open: product fix, §4). Flows 1-4 and 7 passed the first time. Confirmed live: GET /projects/{id} is 200 for an offered freelancer without the client name. Playwright output stays in the ignored test-results/.

## 4. Defects fixed

Fixed by the Tech Lead (review F-1..F-4):
- F-1 (product): 404 on accept/decline after a reassign. Added the kind notFound in src/web/src/shared/lib/apiProblem.ts; src/web/src/features/freelancer/OfferDialogs.tsx closes the dialog and reloads. Unit test in src/web/src/test/projects-shared.test.tsx.
- F-2: admin queue search hint (src/web/src/locales/{ar,en}/queue.json) now says reference; e2e/b2-admin.spec.ts searches by reference.
- F-3: src/web/vite.config.ts maxWorkers: 2 (random jsdom timeouts under load).
- F-4: e2e/b2-freelancer.spec.ts Projects link selector.
No API change.

## 5. Open points

From this task:
- **Postman (R-6):** there is no Postman collection in `docs/` or `src/` (only mentions in the p5 M1 notes). Nothing to update; creating one from `docs/api/openapi.json` (import into Postman) is the practical way. Open.
- Not asserted live: a null linkedDesignServiceId clears the link (unit-tested only).
- Queue search matches references only (FR-67); search by project title or client name needs an API change later (review F-5).

From T1-T4 (`docs/build/p5-m3-notes.md`):
- Not built: map pin, cards view, list filters (date/service/city), inline OTP on Review, drag-and-drop upload, client home dashboard, freelancer home tiles.
- Add-service dialog has no "my own design" upload; project page has no tabs (Messages and deliveries are B3); wizard after submit goes to the list, not to the project page (`WizardPage.tsx:128`, one line).
- Admin queue has no client column (API has no client name on `ServiceSummaryDto`); candidates do not show cities and services (API); no queue filters by service or city; no admin project page.
- Hand-over accept returns 409 until B3: the UI shows a warning inside the dialog; remove that branch in B3.
- My work has no "Past" tab (needs an API field), no filters, no card layout below md; no chat or deliveries.
- `wizard.loadError` string unused. Test flakiness under parallel load (raise `testTimeout` or limit workers in QA).
- Go-live cleanup: remove the `qa-p5m3-*` accounts and their projects (client's to-do).
