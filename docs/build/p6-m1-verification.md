# p6 M1 verification: B3 backend (delivery, revisions, hand-over, ratings)

Task t1, Backend Developer, 2026-12-22. Status: **code, tests, dev + staging and smoke done; Tech Lead review pending.**

## 1. Results

| Check | Result |
|---|---|
| `dotnet build` (whole solution) | 0 errors, 0 warnings |
| Unit tests | **131 / 131** (B3: 13 new in `B3WorkflowUnitTests`) |
| Architecture tests | **6 / 6** (R-3 new: `StatusEngineTests`) |
| Integration tests (native PostgreSQL, `dsr_dev`) | **178 / 178** (14 new in `B3DeliveryApiTests`) |
| Migrations | **none needed**: `delivery_rounds`, `deliverables`, `service_info_requests`, `ratings` and their triggers exist since the initial schema. `migrate.ps1` ran on dev and staging: "database ready", no pending migration |
| Staging backup (before migrating) | `C:\Users\khaled\AppData\Local\dsr\staging\backups\dsr_staging-20261222-083840.dump` (775,458 bytes) |
| Smoke on staging (`scripts/smoke.ps1`) | **PASS 28, FAIL 0, SKIP 10** (`docs/testing/smoke/2026-12-22-staging.md`). The first run showed 8 web failures only because the staging web host (:5301) was not running; after `deploy-web.ps1` all passed |
| `docs/api/openapi.json` | Re-exported by `OpenApiDocumentTests` from the running app. 17 B3 path entries added. The enum values added by a schema transformer earlier (Design/Implementation, None/Required/Optional) are still there; nothing was lost. The only removal in the diff is `ConsentInfo`, which moved position, not content |

## 2. Transitions and tests

Unit = `B3WorkflowUnitTests` (pure state machine). API = `B3DeliveryApiTests` (`Full` = `Full_flow_design_revision_accept_handover_double_acceptance_questions_and_rating`).

| T | What | 200 / success | 403 (wrong role) | 409 / 400 |
|---|---|---|---|---|
| T-06 | Design COMPLETED, designer is an eligible implementer: auto offer (hand-over flag, name hidden from client) | `T06_system_offers…`, API `Full` | `T06_T07_are_system_only…` | `T06_T07_…` (needs WAITING_FOR_DESIGN) |
| T-07 | Designer not eligible: service goes to the queue | `T06_T07_…`, API `Handover_goes_to_the_queue_when_the_designer_is_not_an_implementer_T07` | `T06_T07_…` | `service_not_waiting_for_design` |
| T-08 | Freelancer accepts the hand-over (1st acceptance; B2 409 stub removed) | `T08_freelancer_accepts…`, API `Full`, `Client_declines_the_implementer…` | `T08_T09_wrong_role…`; API `Wrong_role_is_403…` | `offer_not_pending` (`T08_T09_…`) |
| T-09 | Client approves (2nd acceptance); also in batch | `T08_…`, API `Full`, `Batch_approval_reports_each_service_on_its_own` | `T08_T09_…`; API `Wrong_role_…` (freelancer, batch) | `approval_not_pending` (`Wrong_status_is_409…`) |
| T-10 | Client declines the freelancer (reason required) | `T10_client_declines…`, API `Client_declines_the_implementer_with_a_reason_T10…` | `T10_…`; API `Wrong_role_…` (admin) | 400 short reason; `approval_not_pending` |
| T-11 | Freelancer asks the client | `T11_T12_ask…` (both origins), API `Full`, `Wrong_status_…` | `T11_T12_…`; API `Wrong_role_…` | 400 short question; `service_not_askable` |
| T-12 | Client replies | `T11_T12_…`, API `Full`, `Wrong_status_…` | `T11_T12_…`; API `Wrong_role_…` | 400 empty text; `service_not_awaiting_client` |
| T-13 | Deliver (≥1 file or link) | `T13_T15_deliver…`, API `Full`, `Deliverables_are_frozen…` | `T13_T15_…`; API `Wrong_role_…` | 400 `deliverables` required; `service_not_in_progress` |
| T-14 | Client requests changes (reason; max 3) | `T14_revision_counts…`, API `Full` | `T14_…`; API `Wrong_role_…` | `revision_limit_reached` (`Revision_limit_is_409_until_an_admin_grants…`); `service_not_delivered` |
| T-15 | Re-deliver | `T13_T15_…`, API `Full`, `Revision_limit_…` | `T13_T15_…` | `service_not_in_revision` |
| T-16 | Client accepts the delivery; COMPLETED; triggers T-06/T-07 | `T16_only_the_client_accepts…`, API `Full` | `T16_…`; API `Wrong_role_…` (admin and freelancer: no admin acceptance) | `service_not_delivered`, `service_final` (`Wrong_status_…`) |

Other rules: admin extra rounds (count 1–5, reason 10–1000, audit row; 403 for client and freelancer; 400; `service_not_started`) in `Revision_limit_…` and `Extra_rounds_need_started_work…`. Deliverables frozen after delivery (`deliverable_frozen`, `service_not_deliverable`, draft hidden from client) in `Deliverables_are_frozen…`. Ratings (1–5, final `already_rated`, `service_not_completed`, 404 for another client, 403 admin/freelancer, hide comment audited, `no_comment`, `already_hidden`, average and count in the admin candidates, freelancer never sees it) in `Rating_is_final…`, `Rating_without_a_comment…`, `Full`. BR-27 (newly assigned freelancer sees the admin's hold reason) in `A_newly_assigned_freelancer_sees…`. Q1b in `Queue_total_equals…`. R-3 in `StatusEngineTests.R3_service_status_is_assigned_only_by_the_state_machine` (reads the compiled IL of every module and the API; only `ServiceStateMachine.Apply` may call the `ProjectServiceItem.Status` setter).

## 3. New endpoints (full table in `src/api/README.md`)

`actions/ask`, `reply`, `deliver`, `request-revision`, `accept-delivery`, `approve-handover`, `decline-handover`; `GET services/{id}/info-requests`, `deliveries`; `POST/DELETE services/{id}/deliverables`; `POST client/handovers/approve`; `POST admin/services/{id}/revisions`; `POST services/{id}/rating`; `GET admin/ratings`, `admin/services/{id}/rating`; `POST admin/ratings/{id}/hide-comment`. Existing `actions/accept` now handles a hand-over offer (T-08). New 409 codes are mapped in `ApiProblems.cs`. `allowedActions` now lists the B3 actions per role and status; `needsMyAction` is true for the client at PENDING_CLIENT_APPROVAL, AWAITING_CLIENT and DELIVERED, and for the freelancer in REVISION.

## 4. Decisions taken (assumptions where the SRS is silent)

1. B3 code lives in the Assignments module (entities, `ServiceWorkflowService` as a partial class, `RatingService`) instead of the empty Deliverables and Ratings modules, because it shares the loader, the assignment rows and the one save. Those two modules stay empty. *Assumption.*
2. No migration: the schema already has everything. The new B3 entities are mapped with `ExcludeFromMigrations` like the other workflow tables.
3. The hand-over offer is an assignment of type `HANDOVER_OFFER` created by SYSTEM (history actor SYSTEM, trigger `DESIGN_COMPLETED`). Eligibility is the B2 rule (active, Implementer role, enabled for that catalog service); otherwise T-07.
4. T-11 question 10–1000 characters (it is the history reason); T-14 revision comment 10–1000 (the table allows 5000; the engine's one reason limit applies). Reply 1–5000. *Assumption.*
5. Extra rounds: 1–5 per grant, only after work started (IN_PROGRESS, AWAITING_CLIENT, DELIVERED, REVISION, ON_HOLD), audited, no status history row (not a status change). *Assumption.*
6. Batch approval is not all-or-nothing: each service is judged and saved on its own, with the code per service. *Assumption.*
7. A hidden rating comment comes back as `null` with `commentHidden: true` to admins; stars stay in the average.
8. A freelancer who was reassigned can still read, read-only, the delivered rounds they prepared (DA-02); the new freelancer takes over an unfinished draft round.
9. The client reads delivered deliverable files through a new file access rule (draft rounds stay private); a removed draft file is detached again.
10. Questions are closed (`CLOSED`) when the service is cancelled or reassigned.
11. Q1b: the queue count skips the `projects` and `catalog_services` joins when no filter needs them (admins and freelancers without city or search).
12. Existing B2 unit test changed: it used T-16 as the "unknown code"; now `T-99`.

## 5. Open points

- File deliverables are tested only through links in the API tests (the upload plus scanner path is the same `FindAttachableAsync` used for references); a test with a real uploaded file is not written.
- The reply cannot carry attachments (the `info_request_attachments` table exists; the API does not use it yet).
- The client's view does not say whether a COMPLETED service was already rated: `rate` stays in `allowedActions`, a second rating gets 409 `already_rated`. Web/mobile may want a flag; the Tech Lead decides.
- No notifications are sent yet (B4); the rating sends none by design.
- The R-3 test allows only `ServiceStateMachine.Apply`; creating a service in DRAFT does not call the setter, so no extra exception was needed.
- The staging servers started for the smoke were stopped by the Tech Lead, and ports 5300 and 5301 are free. The dev server was never started.
- Tech Lead review: **approved**, see `docs/architecture/reviews/2026-12-22-p6-m1.md`. P6M1-1 (the `rated` flag) is to be fixed at the start of M3.
- **P6M1-1 fixed (2026-12-22, p6 M3 t1):** `ServiceSummaryDto.rated` (service detail, project service list, every list) and `rate` leaves `allowedActions` once rated; test `Rated_flag_is_on_the_client_service_views_and_rate_leaves_allowedActions_once_rated_P6M1_1` (second POST still 409 `already_rated`). `docs/api/openapi.json` re-exported: it now also holds the B3 endpoints and schemas that the earlier export lacked, plus `rated`; the 5 enums are unchanged.
