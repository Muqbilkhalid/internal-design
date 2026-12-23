# B2 test cases, part 1b: API, workflow, history, privacy, authorization (B2-API-45..130)

Back to [b2-test-cases.md](../b2-test-cases.md). Previous: [01-api-cases.md](01-api-cases.md) (B2-API-01..44; shorthand `CLI`, `CLI2`, `FRL`, `FRL2`, `ADM`, `ANON`,
`Idem`, `D-svc`, `I-svc-nd`, `I-svc-rd` are explained there). Extra shorthand: `SVC(status)` = a qa-p5m5 service brought to that status by earlier calls;
`ver` = the `version` of the service just read (`GET /services/{id}`); every action body is `{version, reason?, freelancerId?, linkedAction?}`;
action route = `POST /services/{id}/actions/<name>`. Reasons used in cases are 10+ characters unless stated. Hand-over and T-06..T-16 are **B3**: not tested here
except that they are refused (§10). Result before execution: not run.

## 5. Admin queue, candidates, lists (FR-30, FR-31, FR-67)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-45 | P1 | FR-30 | ADM | `GET /admin/queue` with 3 SUBMITTED qa-p5m5 services in the data | 200 paged; the 3 services listed with reference, status, catalog service, project reference; DRAFT services never appear | D,S |
| B2-API-46 | P2 | FR-67 | ADM | `GET /admin/queue?q=<service reference>`; `q=<project title>`; status and paging params (`page=2&pageSize=1`) | reference finds the row; title finds nothing (queue search is by reference only, review F-5); paging consistent | D,S |
| B2-API-47 | P1 | FR-31 | ADM | `GET /admin/services/{id}/candidates` for a design (SUBMITTED) | FRL and FRL2 listed (active, Designer, enabled for the service); a deactivated freelancer, a freelancer without the role, a freelancer not enabled for this service are **not** listed | D,S |
| B2-API-48 | P2 | BR-04 | ADM | Candidates for an implementation: FRL listed, FRL2 (Designer only) not; city outside coverage | city outside coverage shown as a warning flag, not removed | D |
| B2-API-49 | P1 | BR-30 | ADM | A service in PENDING_ACCEPTANCE longer than 48 h (set `offer_sent_at` back 49 h in `dsr_dev` through psql, or IT `reminderDue`); read queue and `GET /services/{id}` | `reminderDue` true (and `offerSentAt` set) after 48 h, false before; no email is sent in B2 (job is B4) | D (IT S) |
| B2-API-50 | P1 | FR-32 | CLI | `GET /services` and `GET /services?ProjectId=<id>&Status=SUBMITTED&Page=1&PageSize=10` | only CLI's own services, filters work; CLI2's services never appear | D,S |

## 6. Assign, accept, decline (T-03, T-04, T-05, BR-04, BR-09, BR-28)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-51 | P1 | T-03 | ADM | `assign` SVC(SUBMITTED) design with `{version, freelancerId: FRL}` and Idem | 200; status PENDING_ACCEPTANCE; `currentFreelancer` = FRL; `offerSentAt` set; history row SUBMITTED to PENDING_ACCEPTANCE by ADM; an assignment record exists | D,S |
| B2-API-52 | P1 | BR-04 | ADM | Assign to: FRL2 for an implementation, a deactivated freelancer, a client user id, an unknown id | 422 `freelancer_not_eligible` (unknown id 404 or 422, record); status unchanged | D,S |
| B2-API-53 | P1 | T-03 | ADM | `assign` on a service in each of PENDING_ACCEPTANCE, IN_PROGRESS, ON_HOLD, CANCELLED, DRAFT | 409 `service_not_submitted` (DRAFT may be 404; record); status unchanged, no history row | D |
| B2-API-54 | P1 | BR-09 | ADM | `assign` on an implementation in WAITING_FOR_DESIGN | 409 `service_not_submitted`; stays WAITING_FOR_DESIGN | D,S |
| B2-API-55 | P1 | BR-28 | CLI | After B2-API-51: `GET /services/{id}`, `GET /services?ProjectId=`, `GET /projects/{id}`, `GET /projects/{id}/history`, `GET /services/{id}/history` | status PENDING_ACCEPTANCE visible; FRL's name, id, e-mail, mobile **absent** from every JSON body (search the text for the QA name) | D,S |
| B2-API-56 | P1 | FR-33 | FRL | `GET /freelancer/offers` | the offer listed with brief data (service, project title, city, budget, spaces); `reminderDue` field present; client's e-mail and mobile absent (BR-29) | D,S |
| B2-API-57 | P1 | BR-17 | FRL | `GET /services/{id}`, `GET /projects/{id}` for the offered service | 200 both (the brief is visible); no client contact data; FRL2 (not offered) gets 404 | D,S |
| B2-API-58 | P1 | T-04 | FRL | `accept` the offer with `{version}` and Idem | 200; status IN_PROGRESS; history row PENDING_ACCEPTANCE to IN_PROGRESS by FRL; `GET /freelancer/offers` no longer lists it | D,S |
| B2-API-59 | P1 | T-04 | FRL | `accept` again (new Idem key, current version) | 409 `offer_not_pending` | D,S |
| B2-API-60 | P1 | BR-17 | FRL2 | `accept` / `decline` an offer made to FRL | 404 each (does not leak the offer) | D,S |
| B2-API-61 | P1 | T-04 | CLI, ADM | `accept` and `decline` as the owning client, and as admin | 403 each; status unchanged | D,S |
| B2-API-62 | P1 | T-05 | FRL | New offer; `decline` with a reason of exactly 10 chars | 200; status SUBMITTED; no current freelancer; history row PENDING_ACCEPTANCE to SUBMITTED by FRL with the reason; the assignment record is closed as declined | D,S |
| B2-API-63 | P1 | BR-14 | FRL | `decline` with reason missing, 9 chars, spaces only, 1001 chars, 1000 chars | missing, 9, spaces, 1001: 400 `validation_failed`; 1000: 200 (use a fresh offer for the last) | D,S |
| B2-API-64 | P1 | BR-28 | CLI | After a decline: read service, project, history as the client | status SUBMITTED; no trace of the decline or of FRL (no assignment row, no T-05 row) | D,S |
| B2-API-65 | P2 | T-03/T-05 | ADM, FRL | Decline, then assign the same service to FRL again, then to FRL2 | allowed each time (new assignment record); admin history shows every assignment and the decline reason | D |
| B2-API-66 | P2 | T-21 | FRL | Offer to FRL, ADM reassigns to FRL2 (§8), FRL then `accept` | 404 or 409 `offer_not_pending` (record); status unchanged | D |

## 7. Hold and resume (T-17, T-18)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-67 | P1 | T-17 | ADM | `hold` SVC(IN_PROGRESS) with reason | 200 ON_HOLD; history IN_PROGRESS to ON_HOLD with reason by ADM; the freelancer's `GET /services/{id}` shows ON_HOLD | D,S |
| B2-API-68 | P1 | T-17 | ADM | `hold` with reason missing, 9 chars, 1001 chars | 400 `validation_failed` | D,S |
| B2-API-69 | P1 | T-17 | ADM | `hold` on SUBMITTED, PENDING_ACCEPTANCE, WAITING_FOR_DESIGN, ON_HOLD, COMPLETED/CANCELLED | 409 `service_not_holdable` (final: `service_final`, record) | D |
| B2-API-70 | P1 | T-18 | ADM | `resume` the ON_HOLD service | 200; back to the status it had before the hold; history ON_HOLD to that status | D,S |
| B2-API-71 | P1 | T-18 | ADM | `resume` a service that is not ON_HOLD | 409 `service_not_on_hold` | D,S |
| B2-API-72 | P1 | T-17 | CLI, FRL | `hold` and `resume` as client and as the assigned freelancer | 403 each | D,S |
| B2-API-73 | P3 | T-17 | ADM | AWAITING_CLIENT, DELIVERED, REVISION to ON_HOLD | **IT only**: those states exist from B3 (`B2WorkflowUnitTests`); listed so the B3 run re-tests them over HTTP | IT |

## 8. Reassign (T-21, BR-18, BR-27)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-74 | P1 | T-21 | ADM | `reassign` SVC(IN_PROGRESS, FRL) to FRL3 (another eligible designer) with reason | 200 PENDING_ACCEPTANCE (normal offer, not hand-over); current freelancer FRL3; history row + assignment record (FRL closed, FRL3 open) | D,S |
| B2-API-75 | P1 | T-21 | ADM | `reassign` a PENDING_ACCEPTANCE and an ON_HOLD service | 200 each (ON_HOLD: resume status cleared or kept; record) | D |
| B2-API-76 | P1 | BR-14 | ADM | `reassign` with reason missing / 9 chars / `freelancerId` missing | 400 `validation_failed` | D,S |
| B2-API-77 | P1 | T-21 | ADM | `reassign` to the freelancer who already holds it | 422 `same_freelancer` | D,S |
| B2-API-78 | P1 | BR-04 | ADM | `reassign` to a non-eligible freelancer | 422 `freelancer_not_eligible` | D,S |
| B2-API-79 | P1 | T-21 | ADM | `reassign` on SUBMITTED, WAITING_FOR_DESIGN, CANCELLED | 409 `service_not_reassignable` (final: `service_final`, record) | D |
| B2-API-80 | P1 | BR-18 | FRL | After B2-API-74, FRL calls `GET /services/{id}`, `/history`, a file of the project, `accept` | all 404/403 at once (write and read access gone); FRL3 sees the service | D,S |
| B2-API-81 | P2 | BR-27 | ADM, FRL3 | After a reassign: history is still complete, files and revision counter stay | FRL3 sees the full service history from the start; revision counter unchanged | D |
| B2-API-82 | P1 | T-21 | CLI, FRL | `reassign` as client and freelancer | 403 | D,S |

## 9. Cancel and unlink (T-19, T-20, T-22, BR-19, OQ-7, OQ-10)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-83 | P1 | T-19 | CLI | `cancel` SVC(SUBMITTED) with a 10+ char reason | 200 CANCELLED; history SUBMITTED to CANCELLED by CLI with the reason; project status re-derived | D,S |
| B2-API-84 | P1 | T-19 | CLI | `cancel` SVC(WAITING_FOR_DESIGN), SVC(PENDING_ACCEPTANCE) | 200 each; after the PENDING_ACCEPTANCE one the offered freelancer's offer disappears (`/freelancer/offers`, GET service 404) | D,S |
| B2-API-85 | P1 | OQ-10 | CLI | `cancel` SVC(IN_PROGRESS) | 409 `cancel_not_allowed_after_work_started`; status unchanged | D,S |
| B2-API-86 | P1 | BR-14 | CLI, ADM | `cancel` with reason missing / 9 chars / 1001 chars | 400 `validation_failed` | D,S |
| B2-API-87 | P1 | T-20 | ADM | `cancel` SVC(IN_PROGRESS), SVC(ON_HOLD), SVC(PENDING_ACCEPTANCE), SVC(SUBMITTED) | 200 CANCELLED each; history by ADM with reason | D,S |
| B2-API-88 | P1 | BR-15 | ADM, CLI | `cancel` a CANCELLED service; then try every action (assign, hold, accept) on it | 409 `service_final` each; nothing reopens | D,S |
| B2-API-89 | P2 | T-20 | CLI, ADM | `cancel` a DRAFT service | 409 `service_not_cancellable` (a draft is deleted, not cancelled) | D |
| B2-API-90 | P1 | BR-19 | CLI | Design with a waiting implementation (WAITING_FOR_DESIGN); `cancel` the design with **no** `linkedAction` | 400 `validation_failed` (`linkedAction` required); both unchanged | D,S |
| B2-API-91 | P1 | BR-19 | CLI | Same, `linkedAction: "cancel"` | 200; design and implementation both CANCELLED, each with its own history row and the reason | D,S |
| B2-API-92 | P1 | BR-19 | CLI | Same, `linkedAction: "unlink"` as the client; and `linkedAction: "bogus"` | unlink as client refused (403 or 400, record) and nothing changes; bogus 400 | D,S |
| B2-API-93 | P1 | T-22 | ADM | Same, `cancel` the design as ADM with `linkedAction: "unlink"` | design CANCELLED; the implementation becomes SUBMITTED (history T-22 row with the reason, by ADM); it appears in the admin queue | D,S |
| B2-API-94 | P1 | T-22 | ADM | `unlink-design` on SVC(WAITING_FOR_DESIGN) with reason | 200 SUBMITTED; `linkedDesignServiceId` cleared | D,S |
| B2-API-95 | P1 | T-22 | ADM, CLI | `unlink-design` on a service that is not WAITING_FOR_DESIGN; reason missing; as client | 409 `service_not_waiting_for_design`; 400; 403 | D,S |
| B2-API-96 | P1 | §4.4 | CLI | Project with 2 services: cancel one, then the other | after the first: ACTIVE; after the second: CANCELLED and `closedAt` set | D,S |
| B2-API-97 | P1 | §4.4 | ADM | Derivation after assign/accept/decline/hold on one of two services | project stays ACTIVE throughout; list endpoint agrees with detail | D |
| B2-API-98 | P2 | §4.4 | IT | Project COMPLETED when all services are final and at least one COMPLETED; DRAFT when all services DRAFT | `Project_status_is_derived_from_services` (COMPLETED needs T-16, B3) | IT |

## 10. Hand-over and B3 transitions are refused (not in B2)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-99 | P1 | T-08 | IT | A hand-over offer (flagged) accepted by the freelancer | 409 `transition_not_allowed` until B3 (`B2WorkflowUnitTests`, no HTTP way to create the offer) | IT |
| B2-API-100 | P2 | T-06..T-16 | ADM, CLI, FRL | Call `accept` on SUBMITTED / WAITING_FOR_DESIGN / IN_PROGRESS; `decline` on IN_PROGRESS; any action name not in the list (`/actions/deliver`) | 409 `offer_not_pending` for accept/decline; unknown action 404; no state changes, no history rows | D,S |
| B2-API-101 | P1 | T-02 | CLI | Complete an implementation's design: the design cannot become COMPLETED in B2, so the waiting implementation never changes by itself | implementation stays WAITING_FOR_DESIGN for the whole run (no automatic T-06/T-07) | D |

## 11. History and timelines (AUD-01, AUD-02, FR-35)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-102 | P1 | AUD-01 | ADM | `GET /services/{id}/history` after: submit, assign, accept, hold, resume, reassign | rows in time order; each has `kind`, from-status, to-status, actor (name and role), `createdAt`, reason where required; assignment rows (`ASSIGNMENT`) for assign and reassign with the freelancer | D,S |
| B2-API-103 | P1 | BR-28 | CLI | Same service history as the client | `STATUS` rows only; no `ASSIGNMENT` rows; no T-05 decline row; no offered freelancer; assigned freelancer's name appears only after acceptance | D,S |
| B2-API-104 | P1 | AUD-01 | FRL | History as the assigned freelancer; as FRL2 (not assigned) | assigned: 200 rows, no client contact data; FRL2: 404 | D,S |
| B2-API-105 | P1 | AUD-01 | CLI | `GET /projects/{id}/history` after submit and add-service | one row per service transition (T-01 / T-02 / FR-27), actor = CLI, timestamps in UTC ISO | D,S |
| B2-API-106 | P1 | AUD-01 | ADM | Every action of §6..§9 leaves exactly one history row (count rows before and after a replayed Idem call) | one row per real transition; replay adds none; refused calls (409/403/400) add none | D,S |
| B2-API-107 | P1 | AUD-01 | DBA/ADM | Try `UPDATE` and `DELETE` on `service_status_history` through psql with the app role | refused (REVOKE or append-only trigger) | D (S by smoke) |
| B2-API-108 | P2 | AUD | CLI2 | `GET /services/{id}/history`, `/projects/{id}/history` of CLI's records | 404 | D,S |

## 12. Privacy of the offered freelancer, contact data (BR-28, BR-29, DA-05)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-109 | P1 | BR-28 | CLI | While PENDING_ACCEPTANCE, scan the raw JSON of 6 endpoints (service, services list, project, project history, service history, files list of the project) for the freelancer's name, id and e-mail | absent in all; `currentFreelancer` null or omitted | D,S |
| B2-API-110 | P1 | BR-28 | CLI | After FRL accepts | `currentFreelancer` shows name and work roles (no e-mail, no mobile) | D,S |
| B2-API-111 | P1 | BR-28 | CLI | After a reassign to PENDING_ACCEPTANCE the previous freelancer is hidden too | previous name is not shown while the new offer is pending | D |
| B2-API-112 | P1 | BR-29 | FRL, CLI | Scan every freelancer-visible response for the client's e-mail, mobile, and full address text beyond what the brief allows; scan every client response for the freelancer's contact data | none found (record fields shown) | D,S |

## 13. Concurrency and idempotency

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-113 | P1 | NFR | ADM | Read `ver`; another admin changes the service (hold); first admin sends `cancel` with the old `version` | 409 `status_changed`; nothing changed by the stale call | D,S |
| B2-API-114 | P1 | NFR | any | Every action route with a missing `version` | accepted (version optional) and works on the current state, or 400 (record); never a 500 | D |
| B2-API-115 | P1 | NFR | ADM | Same `assign` with the same Idem key twice | second is a 200 replay; one assignment record, one history row | D,S |
| B2-API-116 | P1 | NFR | ADM | Same Idem key, different body (other freelancer) | 422 `idempotency_key_reused` | D,S |
| B2-API-117 | P2 | NFR | ADM x2 | Two admins `assign` the same SUBMITTED service at the same moment (two parallel calls with different freelancers) | one 200 and one 409 (`service_not_submitted` or `status_changed`); exactly one assignment open | D |
| B2-API-118 | P2 | NFR | CLI, ADM | Client cancels while admin assigns at the same moment | consistent final state, matching history, no orphan offer | D |

## 14. Authorization matrix (all B2 routes; BR-17, BR-26)

Run all B2 routes (the integration test covers 27) with each credential. Expected per cell: **ANON** 401; **allowed role on own record** 2xx; **wrong role** 403;
**right role, other person's record** 404 (403 for a file or route that cannot reveal existence; record). Use real ids of qa-p5m5 records.

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B2-API-119 | P1 | BR-17 | ANON on every route: `GET/POST /projects`, `/projects/{id}` (GET, PUT, DELETE), `/submit`, `/services` (POST, PUT, DELETE), `/references` (POST, DELETE), `POST /files`, `GET /files/{id}` (+`/url`, `/content`), `GET /services`, `/services/{id}`, both `/history`, `GET /admin/queue`, `/candidates`, the 8 action routes, `GET /freelancer/offers` | 401 on every one | D,S |
| B2-API-120 | P1 | BR-17 | CLI on admin and freelancer routes: `/admin/queue`, `/candidates`, `assign`, `reassign`, `hold`, `resume`, `unlink-design`, `accept`, `decline`, `/freelancer/offers` | 403 each | D,S |
| B2-API-121 | P1 | BR-17 | FRL on client routes: `POST/PUT/DELETE /projects*`, `/submit`, `/services` (POST/PUT/DELETE), `/references`; on admin routes: queue, candidates, assign, reassign, hold, resume, unlink-design; `cancel` | 403 each (`cancel` by a freelancer 403) | D,S |
| B2-API-122 | P1 | BR-26 | ADM on client-only and freelancer-only routes: `POST /projects`, submit, add service, references, `accept`, `decline`, `/freelancer/offers` | 403 each (admins do not act for a client or freelancer) | D,S |
| B2-API-123 | P1 | BR-17 | CLI2 on CLI's project, service, file, references, history, `cancel`; unassigned FRL2 on a service and project it was never offered | 404 each; FRL2's `GET /projects` and `/freelancer/offers` lists do not contain them | D,S |
| B2-API-124 | P1 | BR-17 | Role-shaped lists: `GET /projects` as CLI (own incl. drafts), as FRL (only assigned or offered, never drafts), as ADM (all non-draft); `GET /services` likewise | counts match the data set; a CLI draft never shows to FRL or ADM; ADM can open a CLI draft by id: 404 | D,S |
| B2-API-125 | P1 | NFR | Token problems on 3 routes: garbled token, expired token (wait or a token with a past `exp` from the IT helper), a deactivated user's old token (ADM deactivates FRL, FRL calls `GET /freelancer/offers`) | 401 each; deactivated user refused | D |
| B2-API-126 | P1 | BR-22 | ADM deactivates FRL while FRL has an IN_PROGRESS service; then after reassigning it | first 409 `freelancer_has_active_assignments` (code as in B1; record); then 200 | D |

## 15. Validation, errors, language

| ID | P | Ref | Case: steps | Expected | Env |
|---|---|---|---|---|---|
| B2-API-127 | P1 | NFR | On 5 routes (project create, add service, reference, assign, decline): malformed JSON, wrong content type, body `null`, unknown id format (`/projects/abc`), a valid but unknown GUID | 400 for malformed/format; 404 for unknown GUID; never 500; body is problem+json with `code`, no stack trace or SQL | D,S |
| B2-API-128 | P1 | FR-70 | `PATCH /me` {fullName, preferredLanguage: `AR`} then `EN`; read `GET /me` (as CLI, from the mobile onboarding flow) | 200; the language is saved and returned; the last value wins (P3M7-1) | D,S |
| B2-API-129 | P2 | FR-70 | `PATCH /me` with `preferredLanguage` `FR`, empty, missing, `ar` lower case | 400 `validation_failed` for FR, empty, missing; lower case: record (accepted or 400) | D |
| B2-API-130 | P2 | NFR | Error text language: send `Accept-Language: ar` and `en` on a 409 and a 400 | `code` identical in both; `title`/`detail` language as designed (record); no mix-up of codes | D |

## 16. Coverage map (transitions and routes)

| Item | Cases |
|---|---|
| T-01 / T-02 / FR-27 | 11, 12, 18, 27, 28, 105 |
| T-03 assign | 51-54, 65, 115-117 |
| T-04 accept | 58-61, 66 |
| T-05 decline | 62-65 |
| T-17 hold / T-18 resume | 67-73 |
| T-19 client cancel | 83-86, 88-92, 96 |
| T-20 admin cancel | 87, 88, 96 |
| T-21 reassign | 74-82 |
| T-22 unlink | 93-95 |
| T-06..T-16 refused (B3) | 99-101 |
| Routes: projects (7), services in project (3), references (2), files (4), service reads (4), queue and candidates (2), 8 actions, offers (1), `PATCH /me` | 01-44, 45-130 as listed; 119-124 hit every route |
| 400 / 403 / 404 / 409 / 422 | 400: 08, 16, 63, 68, 76, 86, 90, 127; 403: 20, 61, 72, 82, 120-122; 404: 10, 60, 80, 108, 123; 409: 17, 53, 59, 69, 71, 79, 85, 88, 113; 422: 22, 24, 34-36, 52, 77, 116 |
