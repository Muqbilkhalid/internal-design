# p6 M3 – Web B3: verification

Date: 2026-12-22. Build notes (screens, routes, decisions, live fixes): `docs/build/p6-m3-notes.md`.
Tech Lead review: `docs/architecture/reviews/2026-12-22-p6-m3.md`.

## 1. Tasks

| Task | Agent | Result |
|---|---|---|
| t1 P6M1-1 `rated` flag | backend-developer | `ServiceSummaryDto.rated`; `rate` leaves `allowedActions` once rated. Test `Rated_flag_is_on_the_client_service_views_and_rate_leaves_allowedActions_once_rated_P6M1_1`. API tests: unit 131, architecture 6, integration 180, all pass. `openapi.json` re-exported (B3 paths were missing from the previous export). |
| t2 Freelancer screens | frontend-web-developer | Types regenerated; ask, draft round (files + https links), deliver / site hand-over, own rounds read-only, hand-over accept (B2 409 workaround removed). |
| t3 Client screens | frontend-web-developer | Reply, delivery review (accept / revision with revisions left), hand-over page `/client/projects/:projectId/handover` (batch approve + per-card decline, per-service results, no rating), rate once. |
| t4 Admin screens + specs | frontend-web-developer | Grant extra rounds (1–5 + reason), `/admin/ratings` with hide comment, average in candidates (already in B2, test added). B3 Playwright specs. |
| t6 Live fixes | frontend-web-developer | 1 app fix (`Field.tsx` errors get `role="alert"`), 5 spec fixes. |
| t5 Live checks + review | tech-lead-architect | This file and the review. |

## 2. Build and unit tests (Tech Lead re-run)

| Check | Result |
|---|---|
| `npm test` (vitest) | 228 passed, 4 skipped (live sign-in), 16 files |
| `npm run lint`, `npm run build` | pass |
| `npx tsc -p e2e/tsconfig.json`, `npx eslint e2e` | pass (t6) |
| New unit test files | `freelancer-delivery.test.tsx` (20), `client-delivery.test.tsx` (21), `admin-delivery.test.tsx` (14) |

## 3. Live checks (dev API :5189 + Vite :5180, AR and EN)

Run by the Tech Lead with `npm run e2e:b3:freelancer|client|admin` (`scripts/e2e.mjs dev`, random admin password through
the DbTool, never stored; accounts `qa-p6m3-*`). First run: 9/14; after t6: **14/14**.

| # | Flow | AR | EN |
|---|---|---|---|
| 1 | Freelancer: ask the client, add a file and a link, deliver, revision, deliver again, accepted | pass | pass |
| 2 | Freelancer: hand-over offer accepted (waits for the client); site hand-over with a photo | pass | pass |
| 3 | Client: answer a question, review, ask for changes (revisions left shown), accept the design | pass | pass |
| 4 | Client: hand-over approval, one service, then a batch of two with one declined | pass | pass |
| 5 | Client: site hand-over accepted, then rate once (form gone, `rated`) | pass | pass |
| 6 | Admin: grant extra rounds (reason and count checked, audited) | pass | pass |
| 7 | Admin: ratings list, hide comment (reason checked), average in candidates | pass | pass |

Regression: B2 specs re-run after the `Field.tsx` change: client 10/10, admin 4/4, freelancer 4/4 (18/18).
Playwright output (`test-results/`, `playwright-report/`) is git-ignored and not committed.

## 4. Open points

- All servers started for this run (API :5189 and :5253, Vite :5180) have stopped; none is left running.
- `GET admin/ratings` has no client name (short id shown); hand-over card has no freelancer bio (API gives id + name). B4 candidates.
- Reassigned freelancer: no "Past" tab in My work; read-only state inferred from missing actions (page doesn't know the viewer's freelancer id).
- `grant-revisions` is not in `allowedActions`; the button shows by status and the API 409 covers the rest.
- Rating comment limit 2000 (server) vs 1000 in the wireframe; DLG-14 said 1–3 extra rounds, built 1–5 (API, decision 2026-12-22).
- No preview lightbox / "download all"; replies have no attachments (P6M1-3, B4).
- Stray folder `src/web/src/src/` from B2 to delete (M6).
- QA-data cleanup before go-live: `qa-p6m3-*` accounts.
