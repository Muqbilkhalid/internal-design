# p6 M4 verification: Mobile B3 (client review, revision, hand-over approval, rating)

Task t1 (mobile-developer). **Code and tests only, not compiled, not run**: there is no Flutter SDK on this server, so
`flutter pub get`, `flutter analyze` and `flutter test` were not run. The client runs them later (`src/mobile/README.md` §8).
Inputs: `docs/api/openapi.json` (paths, DTOs, enums), `docs/build/p6-m3-verification.md` (the web version), `docs/build/p5-m4-verification.md`.

## 1. Files

New (`src/mobile/`):

| File | What |
|---|---|
| `lib/features/delivery/data/delivery_models.dart` | `DeliveryRound`, `Deliverable`, `InfoRequest`, `BatchApproveItem`, `BatchApproveResult`, `RatingReceipt`, status constants |
| `lib/features/delivery/data/delivery_api.dart` | `DeliveryApi`: the 9 client calls below |
| `lib/features/delivery/application/delivery_providers.dart` | `deliveriesProvider`, `infoRequestsProvider`, `pendingHandoversProvider`, `LinkOpener` (url_launcher behind an interface), `invalidateDelivery` |
| `lib/features/delivery/presentation/delivery_section.dart` | B3 block of the service page: rounds, deliverables (files, links), review actions with revisions left, hand-over entry, "rated" note |
| `lib/features/delivery/presentation/question_and_rating.dart` | answer form (`reply`), rating card (once) |
| `lib/features/delivery/presentation/reason_sheet.dart` | reason sheet (10–1000) for "ask for changes" |
| `lib/features/delivery/presentation/handover_page.dart` | hand-over approval page, single and batch, per-service results |
| `lib/core/l10n/delivery_strings.dart` | all new AR + EN texts (`dl*`, 6 `err*`) |
| `test/features/delivery/{delivery_api,service_delivery,handover_page}_test.dart`, `test/core/router/b3_routes_test.dart` | tests (§4) |

Changed: `project_models.dart` (`ServiceSummary.rated`, B3 action names, `canReply/canReview/canRate/revisionsLeft/revisionLimitReached`),
`project_error_text.dart` (6 B3 codes), `app_localizations.dart` (merges the new maps), `api_providers.dart` (`deliveryApiProvider`),
`app_routes.dart` + `app_router.dart` (`/projects/:id/handover`), `service_detail_page.dart` (adds `DeliverySection`),
`pubspec.yaml` (**`url_launcher: ^6.3.1`**, new dependency), test support (`MockDeliveryApi`, `FakeLinkOpener`, fixtures with `rated`, `revisionsUsed`),
`test/core/l10n/app_localizations_test.dart` (B3 parity).

## 2. Endpoint → code → DTO (checked against `openapi.json`)

| Endpoint | Dart | Request DTO / fields | Response DTO | Screen |
|---|---|---|---|---|
| `GET /api/v1/services/{id}/info-requests` | `DeliveryApi.infoRequests` | none | `InfoRequestDto[]` (`id, question, askedAt, status, answer, answeredAt`) | questions card |
| `POST /api/v1/services/{id}/actions/reply` | `reply` | `ReplyRequest {text (1–5000), version}`, `Idempotency-Key` | `ServiceSummaryDto` | questions card |
| `GET /api/v1/services/{id}/deliveries` | `deliveries` | none | `DeliveryRoundDto[]` with `DeliverableDto[]` (drafts dropped, newest first) | rounds list |
| `GET /api/v1/files/{id}/url` (B2) | `ProjectsApi.fileDownloadLink` | none | `DownloadLinkDto` | open a file deliverable |
| `POST …/actions/accept-delivery` | `acceptDelivery` | `ServiceActionRequest {version}`, `Idempotency-Key` | `ServiceSummaryDto` | review actions |
| `POST …/actions/request-revision` | `requestRevision` | `ServiceActionRequest {version, reason (10–1000)}`, `Idempotency-Key` | `ServiceSummaryDto` | reason sheet |
| `POST …/actions/approve-handover` | `approveHandover` | `ServiceActionRequest {version}`, `Idempotency-Key` | `ServiceSummaryDto` | hand-over page (one) |
| `POST …/actions/decline-handover` | `declineHandover` | `ServiceActionRequest {version, reason (10–1000)}`, `Idempotency-Key` | `ServiceSummaryDto` | hand-over page |
| `POST /api/v1/client/handovers/approve` | `approveHandovers` | `BatchApproveRequest {serviceIds}` (max 50) | `BatchApproveResultDto {items[BatchApproveItemDto], approved, failed}` | hand-over page (2 or more) |
| `POST /api/v1/services/{id}/rating` (201) | `rate` | `RateRequest {stars 1–5, comment ≤2000 or null}` | `RatingReceiptDto` | rating card |
| `GET /api/v1/services` (B2) | `ProjectsApi.listServices` | `Status[]=PENDING_CLIENT_APPROVAL`, `ProjectId`, `PageSize=50` | `PagedResultOfServiceSummaryDto` | hand-over list (filtered with `allowedActions`) |
| `GET /api/v1/services/{id}` (B2) | `getService` | none | `ServiceSummaryDto` with the new `rated` | service page |

Enums used as the API sends them: round `status` `DRAFT | DELIVERED | REVISION_REQUESTED | ACCEPTED`, info request `status` `OPEN | ANSWERED`,
deliverable `kind` `FILE | LINK` (read in `DeliveryDomain.cs`), `allowedActions` `reply, accept-delivery, request-revision, approve-handover, decline-handover, rate`.
Not used by the client app on purpose: `ask`, `deliverables`, `deliver`, `accept`/`decline` (freelancer), `admin/*`.

## 3. Behaviour

- **Every action shows only when `allowedActions` lists it**, never from the status. The rating form needs `rate` **and** `rated == false`;
  once rated the form is replaced by "You rated this service". A 409 `already_rated` (another device) reloads the service.
- **Revisions left** (`revisionsAllowed − revisionsUsed`, never below 0) is shown next to the review actions. At the limit the API drops
  `request-revision`; the screen then shows only Accept and the explanation (409 `revision_limit_reached` has its own text).
- **Site hand-over** = an implementation service's delivery: same rounds list, titled "Site hand-over", button "Accept site hand-over".
- **Hand-over approval** page: one card per service (no rating, no freelancer name). A choice on every card and a reason (10–1000) on each decline
  before Submit. One approval uses `approve-handover`; several use the batch endpoint; each decline is its own call. Every service gets its own
  result line; a failed service stays on the page (with the translated `errorCode`), done ones leave. A lost answer keeps the `Idempotency-Key`.
- **Item 7 (remove the hand-over special case in the accept dialog)**: the mobile app has no freelancer accept dialog (freelancers use the web) and
  contained no B2 409 placeholder for the hand-over accept (searched `lib/` for "handover" / "409": only the `isHandoverOffer` badge exists).
  Nothing to remove. The client's side of that flow (`approve-handover`) is the new page. *Assumption: the "special case" lived only in the web accept dialog (removed in M3).*
- Links open only when `https`; files open through a signed URL from `GET /files/{id}/url`; both through `LinkOpener`.
- Error texts: 6 new Problem Details codes (`revision_limit_reached`, `already_rated`, `approval_not_pending`, `service_not_delivered`,
  `service_not_awaiting_client`, `service_not_completed`) in AR + EN; any other 403/404/409 keeps the generic message.

## 4. Tests (written, not run)

| File | What it checks |
|---|---|
| `delivery_api_test` | DTO parsing (drafts dropped, newest first, string ints, FILE/LINK, open/answered questions, batch counts, receipt, `rated`/`canRate`/`revisionsLeft`/limit flags); each of the 9 calls: method, path, body, `Idempotency-Key`; error → `ApiException` code |
| `service_delivery_test` | answer form (send with version, empty refused, hidden without `reply`, 409 message); rounds list newest first with comment; "Site hand-over" title; opening a link and a file (signed URL), failed open; revisions left; limit state; accept confirm then call, cancel sends nothing; revision reason (short refused, valid sent, 409 closes the sheet, network keeps the text); hand-over entry only with the action; rating (sent, stars required, hidden once `rated`, 409 `already_rated`); Arabic RTL |
| `handover_page_test` | decision logic and batch error mapping; query `PENDING_CLIENT_APPROVAL` + project; no rating on cards; services without `approve-handover` not listed; empty state; one approval → single call; several → one batch call and a failed item shown on its card; mixed approve + decline; validation before sending; whole-batch network error; Arabic RTL |
| `b3_routes_test` | route helper and sign-in redirect |
| `app_localizations_test` | **ARB-parity equivalent**: the app uses hand-written maps, not `.arb` files (decision of p2 M4); the test checks AR and EN have the same keys, none empty, placeholders kept, every getter key exists (`delivery_strings.dart` added to the scan) |

## 5. Open points

1. **Not compiled or run.** First run on the client's MacBook: `flutter pub get` (new dependency `url_launcher`), `flutter analyze`, `flutter test`. Expect small typing fixes, especially in mocktail matchers for nullable named arguments.
2. **Android 11+**: `url_launcher` with https needs a `<queries>` entry for `android.intent.action.VIEW` / `https` in `AndroidManifest.xml`; iOS needs no `LSApplicationQueriesSchemes` for external https. The platform folders are not in the repo yet (created by `flutter create`, `README.md` §8), so this is a to-do for that step.
3. File deliverables open in the browser/viewer through a signed URL that expires (`DownloadLinkDto.expiresAt`); a user who comes back later taps again. No in-app preview or download manager (not in scope).
4. The hand-over page lists services with `PageSize=50` (the batch limit); more than 50 waiting at once would need paging. *Assumption: unrealistic for one project.*
5. No push notification when a delivery arrives or a question is asked; the client sees it when opening the service (notifications are not in B3).
6. Arabic texts are drafts until the client approves the label table.
7. A decline reaches the client only through the hand-over page (a service in `PENDING_CLIENT_APPROVAL` shows "Review hand-over" on its page too); no project-level badge yet.
8. Decisions to record: rating is write-once and hidden after `rated`; the batch is used from 2 approvals up; `url_launcher` added as a dependency.

## Tech Lead review (2026-12-22)

Checked: all 9 `DeliveryApi` paths in `src/mobile/lib/features/delivery/data/delivery_api.dart` against `docs/api/openapi.json` and `DeliveryControllers.cs`. GET info-requests, POST reply, GET deliveries, accept-delivery, request-revision, approve-handover, decline-handover, POST `/client/handovers/approve` and POST rating all match. Mobile calls no freelancer or admin endpoints, which is correct for a client-only app. No secrets and no hard-coded URLs were added.

| # | Severity | Finding | Action |
|---|---|---|---|
| R1 | Info | Item 7 (hand-over special case in the accept dialog): the mobile app has no freelancer accept dialog, so the B2 409 placeholder existed only on the web, where M3 already removed it. | None |
| R2 | Low | `url_launcher` is a new dependency. Android needs an https `<queries>` entry once the platform folders exist. | Client runs `flutter pub get` (README §8). Recorded as an open point. |
| R3 | Low | Nothing was compiled or tested here (no Flutter SDK). | `flutter analyze` + `flutter test` on the client's Mac, together with M5 QA |

No blockers. Approved for submission.
