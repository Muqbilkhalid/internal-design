# p6 M3 notes (Web B3: delivery, review, hand-over, ratings)

## Freelancer (t2)

Result: `npm run typecheck`, `npm run lint`, `npm run build` green; `npm test` **193 passed, 4 skipped** (14 files + 1 skipped; skipped = live sign-in).
New file `test/freelancer-delivery.test.tsx`: **20 tests** (rules 4, screens 16). `freelancer.test.tsx`: the two hand-over-409 tests were replaced by two B3 tests
(accept leaves the offer waiting for the client; 409 `offer_not_pending` in Arabic), and the old accept test now mocks the new GET calls.
Not run: browser checks against the dev API in AR and EN (the Tech Lead runs the live checks).

### API types
`src/api/generated/schema.d.ts` regenerated from `docs/api/openapi.json` (B3 endpoints, `DeliveryRoundDto`, `DeliverableDto`, `InfoRequestDto`, `rated` on `ServiceSummaryDto`). No type breaks in B1/B2 code.
The shell here cannot copy files, so `src/web/openapi.json` is **still the old copy**. The types were generated straight from the docs file
(`npm exec openapi-typescript docs/api/openapi.json -o src/web/src/api/generated/schema.d.ts`). To align the copy: `Copy-Item docs\api\openapi.json src\web\openapi.json`, then `npm run api:gen` (same result).
Note: int32 fields come as `number | string` in the types (e.g. `roundNo`): wrap in `Number(...)`.

### Routes
No new route. The B3 freelancer screens live on **FW-05** `/freelancer/work/:serviceId` (the page also serves a reassigned freelancer, read-only).

### Files (under `src/web/src`)
- `features/freelancer/deliveryApi.ts`: `askClient`, `listInfoRequests`, `listDeliveries`, `addDeliverable`, `removeDeliverable`, `deliverRound` (types `InfoRequest`, `DeliveryRound`, `Deliverable`).
- `features/freelancer/deliveryRules.ts`: `canAsk`, `canDeliver` (from `allowedActions`), `isImplementation`, `draftOf`, `frozenRounds`, `linkProblem` (https only, 2048), `questionProblem` (1000), `noteProblem` (2000), `titleProblem` (200), `canSubmitDraft` (>= 1 item, no upload running).
- `features/freelancer/DeliverySection.tsx`: `DeliverySection` (the block on FW-05), `DraftCard` (uploader with purpose `DELIVERABLE`, link form, item list with remove), `DeliverDialog` (DLG-09), `AskDialog` (DLG-08), `QuestionsCard`, `RoundsCard` (frozen rounds, lock icon, revision comment, download through `GET /files/{id}/url`).
- `features/freelancer/WorkPages.tsx` (`WorkServicePage`): loads service, history, project, deliveries and questions; hosts the dialogs; one `conflict()` handler.
- `features/freelancer/OfferDialogs.tsx`: the hand-over `transition_not_allowed` branch removed (B2 workaround).
- `locales/{ar,en}/delivery.json` (new group `delivery`, merged in `shared/lib/i18n.ts`); `locales/{ar,en}/b2.json`: B3 error codes in `errors` (`service_not_askable`, `service_not_awaiting_client`, `service_not_in_progress`, `service_not_in_revision`, `service_not_deliverable`, `deliverable_frozen`, `service_not_delivered`, `service_not_completed`, `service_not_started`, `approval_not_pending`, `revision_limit_reached`, `already_rated`, `no_comment`, `already_hidden`; the client/admin ones are ready for the next tasks) and `fieldErrors` (`max_200/1000/2000/2048`); removed `freelancer.accept.handoverNotYet` and `freelancer.work.laterNote`.

### Decisions
- **Actions follow `allowedActions`:** "Ask the client" needs `ask`; the draft card (upload, link, remove, Deliver) needs `deliver`. Add/remove have no action name of their own, so they show with `deliver`. No other check on status.
- **Read-only:** a freelancer whose service shows no `ask`/`deliver` in IN_PROGRESS or REVISION (a reassigned one) sees a note "read-only view", the frozen rounds and the history, and no buttons. Rounds are always read-only; the lock icon marks them. The draft round is shown only with `deliver`.
- **Upload flow:** the existing `FileUploader` with purpose `DELIVERABLE`; each clean file is attached with `POST /deliverables { fileId }`, then the page reloads. A scanner/type/size rejection is shown under the zone and nothing is attached. Deliver stays disabled while an upload runs (BR-16) or the draft is empty.
- **Links:** `POST /deliverables { url, title }`, checked on the client (https only, <= 2048; title <= 200); server 400 `url`/`title` stay inline.
- **Deliver:** DLG-09 with a summary (files and links), optional note (<= 2000), and the "can't remove after delivery" warning (FR-47). Body `{ note, version }` with one Idempotency-Key per attempt (renewed after any API answer, kept after a network failure). 400 `deliverables` stays in the dialog ("Add at least one file or link"). On success: toast and reload (status becomes DELIVERED, the draft area disappears).
- **Ask:** DLG-08 without attachments (the API has none yet, P6M1 open point); question 1-1000 characters; sends `{ question, version }`. Success: toast, reload (status AWAITING_CLIENT, the client's answers show in "Questions to the client").
- **Implementation (site hand-over):** the labels change to "Site hand-over", "Upload photos and documents", "Submit site hand-over" (wireframe, SRS 3.8) by the catalog type `Implementation`. Same endpoints and rules.
- **Errors:** 409, 403 and 404 close the dialog, toast the API text (AR/EN by code) plus "the page was refreshed", and reload. 400 stays inline (field or dialog alert). Same helper pair as B2 (`describeProblem`, `fieldMessage`).
- **Hand-over accept (B3):** no special case. `POST accept` on a hand-over offer returns the service in PENDING_CLIENT_APPROVAL: toast "Accepted. Waiting for the client's approval." and the page shows the waiting state (existing code path). 409 `offer_not_pending` is a normal conflict (toast and reload).

### Left / open
- "My work" has no "Past" tab (reassigned services are not in `GET /services`' work statuses); a reassigned freelancer reaches the page by link only. Needs an API filter or a list of past services if the PM wants the tab.
- The wireframe's "by a previous freelancer" label on earlier rounds is not shown: the API gives `freelancerId` per round but the page does not know the viewer's freelancer id. Easy to add if `/me` exposes it.
- The ask dialog has no attachments (not in the API).
- Rounds show the delivery date but not the "reviewed" date (`reviewedAt` is in the DTO).
- No drag-and-drop on the upload zone (button only, as in B2).
- Browser pass (AR + EN, RTL) against the dev API is for the Tech Lead's live checks.

## Client (t3)

Result: `npm run typecheck`, `npm run lint`, `npm run build` green; `npm test` **214 passed, 4 skipped** (15 files + 1 skipped). New file `src/test/client-delivery.test.tsx`: **21 tests** (rules 6, questions 2, review 5, rating 3, hand-over 5). `projects-detail.test.tsx` now mocks the two new GETs.
Not run: browser checks against the dev API in AR and EN (the Tech Lead runs the live checks).

### API types
`docs/api/openapi.json` copied to `src/web/openapi.json` (with node) and `npm run api:gen` run: `schema.d.ts` regenerated, no type breaks. The reply route is `POST services/{id}/actions/reply` `{text, version}`.

### Routes
- New: `/client/projects/:projectId/handover` (CW-11, `HandoverPage.tsx`, lazy).
- CW-10 (review) and CW-12 (rate) are **not** separate routes: the review block and decision bar sit on CW-09 `/client/projects/:projectId/services/:serviceId`; reply, request changes, accept and rate are dialogs there (my decision: fewer routes and reloads).

### Files (under `src/web/src`)
- `features/projects/detail/clientDeliveryApi.ts`: `replyToQuestion`, `requestRevision`, `acceptDelivery`, `approveHandover`, `declineHandover`, `approveHandoversBatch`, `rateService`.
- `features/projects/detail/clientDeliveryRules.ts`: `canReply/canAccept/canRequestRevision/canReview/canRate/canApproveHandover`, `revisionsLeft`, `revisionLimitReached`, `roundToReview`, `replyProblem` (1-5000), `commentProblem` (<= 2000), `starsProblem`, `pendingHandovers`, `decisionsReady`, `splitBatch`.
- `features/projects/detail/ClientDelivery.tsx`: `ClientDeliverySection` (next step, open question, review card, rating card, rounds, questions), `ActionDialog` (reply, request changes, accept), `RateDialog`, `HandoverBanner`.
- `features/projects/detail/HandoverPage.tsx` (CW-11). `ServiceDetailPage.tsx` loads deliveries and questions and hosts the section; `ProjectDetailPage.tsx` shows the banner. `freelancer/DeliverySection.tsx`: `ItemRow` exported (signed downloads and links reused).
- `locales/{ar,en}/clientDelivery.json` (group `clientDelivery`, merged in `shared/lib/i18n.ts`); `b2.json` `fieldErrors`: `length_1_5000`, `range_1_5`, `count_1_50`. No plural keys (`{{n}}` through `formatNumber`).

### Decisions
- **Actions follow `allowedActions`:** Reply needs `reply`; Accept `accept-delivery`; Request changes `request-revision`; Rate needs `rate` and `rated` false; hand-over links need `approve-handover`.
- **Review:** the newest DELIVERED round shows files (signed link via `GET /files/{id}/url`), links and note; the bar shows "used x of y · n left". Without `request-revision` and with 0 left: a warning (accept, or ask the platform team for more rounds) and no revision button. Implementation services use "site hand-over" / "snag list" wording. Accept asks for a confirmation ("can't undo").
- **Request changes:** comment 10-1000 (`reason`). **Reply:** 1-5000 (`text`).
- **Hand-over:** Approve/Decline per card, no default; Decline needs a 10-1000 reason and says the platform team picks another. Submit is on when all open cards are decided. Approvals go in one `client/handovers/approve` call; each decline goes to `decline-handover` alone (own Idempotency-Key). Results show per card; a failed card shows the API text and keeps its controls for a retry; a banner counts failures with [Refresh]. The card shows the freelancer's name, the design it follows (link) and the count of its final files; **no rating**.
- **Rating:** 1-5 stars (radio group with labels), optional comment <= 2000 (server limit; the wireframe said 1000), privacy line, and a second step "a rating is final" before sending. When `rated` is true: "You rated this service. A rating is final." and no form. 409 `already_rated` goes the normal conflict way (message, reload, rated state).
- **Errors:** 409/403/404 close the dialog, toast the API text plus "page refreshed" and reload; 400 stays in the dialog. One Idempotency-Key per dialog attempt, renewed after any API answer.

### Left / open
- No short bio on the hand-over card (the API's freelancer reference has only id and name).
- The questions card is titled "Questions to the client" (shared with the freelancer view); client wording can be added.
- Reply has no attachments (not in the API). No lightbox preview or "download all" (one signed download per file).
- Browser pass (AR + EN, RTL) against the dev API is for the Tech Lead's live checks.

## Admin + e2e (t4)

Result: `npm run typecheck`, `npm run lint`, `npm run build`, `npx tsc -p e2e/tsconfig.json`, `npx eslint e2e` green; `npm test` **228 passed, 4 skipped** (16 files + 1 skipped). New file `src/test/admin-delivery.test.tsx`: **14 tests** (rules 3, grant dialog 5, ratings page 6). Playwright specs are written and listed (`playwright test --list`: 14 tests = 7 per language), **not run** (the Tech Lead runs them against the dev API).

### Screens
- **Extra revision rounds** on `/admin/services/:serviceId`: button "Grant extra revisions" (DLG-14) in the page header (`GrantRevisionsDialog.tsx`). Count 1-5 (whole number), reason 10-1000, shows "x of y rounds used". Sends `POST admin/services/{id}/revisions {count, reason, version}` with one Idempotency-Key per attempt. 400 stays inline; 409 (`service_not_started`, `service_final`, stale version), 403, 404 close the dialog, toast the API text and reload.
- **Ratings** `/admin/ratings` (AW-13, new nav item "Ratings"; `RatingsPage.tsx`, lazy route): paged (20), date, freelancer, service reference (link to the admin service page), client (short id: the DTO has only `clientId`), stars (accessible "4 of 5"), comment, status. Filter by freelancer id (UUID check). "Hide comment" opens a dialog: reason 10-500 (the API limit), warning that stars still count and it can't be undone; 409 `already_hidden` / `no_comment` toast and reload. A hidden comment shows "Comment hidden" with its reason and no button; the text itself is not shown.
- **Candidates average**: the table already showed average and count (B2); kept, covered by a test.
- Files: `features/admin/ratingsApi.ts` (API calls and rules: `canGrantRevisions`, `countProblem`, `hideReasonProblem`, `isUuid`), `features/admin/RatingsPage.tsx`, `features/admin/queue/GrantRevisionsDialog.tsx`; edited `AdminServicePage.tsx`, `adminNav.ts`, `app/routes.tsx`, `shared/lib/i18n.ts`, `locales/{ar,en}/common.json` (nav `ratings` + hint); new `locales/{ar,en}/adminDelivery.json` (group `adminDelivery`).

### Decisions
- The API does not list `grant-revisions` in `allowedActions`, so the button shows when the status is IN_PROGRESS, AWAITING_CLIENT, DELIVERED, REVISION or ON_HOLD (or if the action is ever listed); other cases get 409 `service_not_started` / `service_final`.
- Wireframe DLG-14 says stepper 1-3; the API allows 1-5, so 1-5 (task brief). The count error has its own text (the shared `range_1_5` says "stars").
- No stars/date filters on the ratings page (the API filters only by `freelancerId`); the client column is the short client id.

### Playwright B3 (not run)
- `e2e/b3-support.ts` reuses `b2-support.ts`; merges all locale groups incl. `delivery`, `clientDelivery`, `adminDelivery`; accounts `qa-p6m3-<tag>-<run>-<n>@dsr.local`; API seeding with Idempotency-Keys (`seedPairs`, `startWork`, `deliverApi`, `askApi`, `replyApi`, `reviseApi`, `acceptApi`, `finishDesign`, `handoverOffers`, `approveHandoverApi`, `completeImplementation`, `rateApi`). No password is written anywhere; `scripts/e2e.mjs` makes the admin password in memory.
- `b3-freelancer.spec.ts` (2 tests): ask, client answers, file + link (http refused), deliver, revision comment shown, deliver again, accepted (read-only, no client name); hand-over offer accept waits for the client (409 on a second accept), approved, site hand-over with a photo, snag list, accepted.
- `b3-client.spec.ts` (3 tests): reply, review (revisions left 3 then 2), request changes (9 chars refused), accept; hand-over approval single, then a batch of 3 cards (2 approved, 1 declined with a reason) with per-card results; site hand-over accepted, rate (no stars refused, "final" step), form gone after reload, second rating 409, freelancer gets 403 on ratings.
- `b3-admin.spec.ts` (2 tests): no grant button before work starts; 3 rounds used, grant 2 (count 6 and 9-char reason refused), "3 of 5", audit entry present, freelancer 403; ratings list filtered by freelancer (stars, comment, service link), invalid id refused, average 4.0 (1) in the candidates of another service, hide comment (9 chars refused), hidden shown, average unchanged, 409 on a second hide, client and freelancer 403.
- Each test runs in the `ar` and `en` projects. npm scripts: `e2e:b3:client`, `e2e:b3:admin`, `e2e:b3:freelancer` (`node scripts/e2e.mjs dev <spec>`).
- Assumptions to check on the first run: a declined hand-over leaves the freelancer (asserted only as not IN_PROGRESS / PENDING_CLIENT_APPROVAL); the implementation is offered only to a freelancer with both roles (the helper creates them so); `POST services/{id}/rating` body is `{stars, comment}`; the audit-log query accepts `action=`; the hand-over page names each decision group by the implementation's catalog name.

### Open
- `GET admin/ratings` has no client name; add it to `RatingDto` if the PM wants it on the list.

### Live fixes (t6, 2026-12-22)
Live run on dev (:5189/:5180) after the fixes: freelancer 4/4, client 6/6, admin 4/4 (AR + EN). Unit tests 228 passed (4 skipped), lint, build, `tsc -p e2e/tsconfig.json` and `eslint e2e` clean.

| Failure | Cause | Fix | Where |
|---|---|---|---|
| freelancer `:21`, client `:25`: no `alert` in the dialog | Field-level errors (`<Field error>`) were plain `<p>`, not announced to screen readers | `role="alert"` on the Field error paragraph (also an accessibility gain for every form) | **App** `src/shared/ui/Field.tsx` |
| freelancer: Deliver click on an empty draft timed out | The app disables Deliver until the draft has a file or link (`canSubmitDraft`), so the "add one" dialog can't open | Spec now asserts the button is disabled | **Spec** `b3-freelancer.spec.ts` |
| freelancer: "not contain client name" failed | The client name `QA P6M3 fl` is a prefix of the project title `QA P6M3 fl <run>`, so the title matched | Client seeded with tag `flc` | **Spec** `b3-freelancer.spec.ts` |
| client `:93`: hand-over submit (n=3) not clickable | The app keeps submit disabled until every decision is valid and shows the 10–1000 length error inline as the user types | Spec asserts disabled, types 9 characters, expects the inline error and a still-disabled button, then a valid reason | **Spec** `b3-client.spec.ts` |
| client `:132`: rate submit timed out | The rate button is disabled until a star is chosen | Spec asserts disabled before choosing a star | **Spec** `b3-client.spec.ts` |
| admin EN `:102`: `4.0 (1)` matched 2 elements | The page text appeared twice (candidate row and elsewhere) | Scoped to the candidate's row | **Spec** `b3-admin.spec.ts` |
