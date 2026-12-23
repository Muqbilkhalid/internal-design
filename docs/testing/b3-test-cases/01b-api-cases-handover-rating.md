# B3 test cases, part 1b: API cases B3-API-59..122 (groups G6..G10)

Back to [b3-test-cases.md](../b3-test-cases.md). Part 1a: [01-api-cases.md](01-api-cases.md). Conventions as in 1a. Fixtures: design D (FRL, a Designer + Implementer) with an implementation service I linked to it
(WAITING_FOR_DESIGN); design DX (FRL2, Designer only) with its implementation IX. All **not run** until t2b.

## G6: WAITING_FOR_DESIGN release and the auto hand-over offer, T-06, T-07

| ID | P | Ref | Role | Request | Expected |
|---|---|---|---|---|---|
| B3-API-59 | P1 | FR-29 | CLI | `GET services/{I}` before D completes | status WAITING_FOR_DESIGN; no freelancer shown |
| B3-API-60 | P1 | T-06 | CLI | D delivered, `accept-delivery` on D | D COMPLETED |
| B3-API-61 | P1 | T-06 | CLI | `GET services/{I}` right after | status PENDING_ACCEPTANCE (hand-over offer to FRL); freelancer **name hidden** from CLI; history WAITING_FOR_DESIGN→PENDING_ACCEPTANCE actor SYSTEM, trigger DESIGN_COMPLETED |
| B3-API-62 | P1 | T-06 | FRL | `GET /freelancer/offers` (or the work list) | I is listed as an offer flagged hand-over, with the design reference |
| B3-API-63 | P1 | BR-27 | CLI | search raw JSON of `GET services/{I}` and the project page for FRL's `qa-p6m5` name and e-mail | not found |
| B3-API-64 | P1 | T-07 | CLI | accept DX (FRL2 is Designer only) | IX goes to the admin queue: status SUBMITTED; history WAITING_FOR_DESIGN→SUBMITTED actor SYSTEM |
| B3-API-65 | P1 | T-07 | ADM | `GET admin/queue` | IX listed as SUBMITTED; I (offered) not in the unassigned list but also listed, as PENDING_ACCEPTANCE (the queue holds offers too) |
| B3-API-66 | P1 | T-06/T-07 | CLI / FRL / ADM | try to trigger T-06/T-07 by an API call (any `actions/*` with the codes) | no endpoint exists; the existing action calls answer 403 or 409, status unchanged (system-only) |
| B3-API-67 | P2 | T-06 | ADM | D cancelled before completion (client cancel with `linkedAction` cancel) | I is CANCELLED; no offer is made |
| B3-API-68 | P2 | T-06 | CLI | D2 completes while its I2 was already assigned by an admin (not waiting) | no second offer; I2 unchanged |
| B3-API-69 | P2 | T-06 | ADM | queue and project page for I after the offer | `needsMyAction` false for CLI at PENDING_ACCEPTANCE (offer not theirs yet) |
| B3-API-70 | P2 | T-06 | FRL | `GET services/{I}` as FRL | design history of D visible only as allowed (BR-27); client contact data absent |

## G7: freelancer accepts or declines the hand-over, T-08

| ID | P | Ref | Role | Request | Expected |
|---|---|---|---|---|---|
| B3-API-71 | P1 | T-08 | FRL | `POST services/{I}/actions/accept` (hand-over offer) | 200 (no longer the B2 409); status PENDING_CLIENT_APPROVAL; history PENDING_ACCEPTANCE→PENDING_CLIENT_APPROVAL actor FRL |
| B3-API-72 | P1 | T-08 | CLI | `GET services/{I}` | `needsMyAction` true; `allowedActions` has `approve-handover`, `decline-handover`; FRL's name visible now |
| B3-API-73 | P1 | T-08 | FRL | `accept` again | 409 `offer_not_pending` |
| B3-API-74 | P1 | T-08 | FRL2 (not offered) | `accept` on I | 403 or 404; status unchanged |
| B3-API-75 | P1 | T-08 | CLI / ADM | `accept` on I | 403 each |
| B3-API-76 | P1 | B3 | FRL (second hand-over I3 offered) | `POST …/actions/decline` `{reason: 20 chars}` | 200; I3 returns to SUBMITTED (admin queue), not CANCELLED; history PENDING_ACCEPTANCE→SUBMITTED reason kept |
| B3-API-77 | P1 | B3 | ADM | `GET admin/queue` and `GET admin/services/{I3}` | I3 in the queue; the decline reason and FRL's name visible to admin; assignment history shows the declined offer |
| B3-API-78 | P2 | B3 | FRL | decline with a 5-char reason | 400 `validation_failed` |
| B3-API-79 | P2 | B3 | ADM | re-assign I3 to FRL3 (normal assignment) | 200; PENDING_ACCEPTANCE as a normal offer (not hand-over); FRL3 accepts → IN_PROGRESS (no client approval) |
| B3-API-80 | P2 | T-08 | FRL | accept a hand-over offer with a stale `version` | 409 `version_conflict` |

## G8: client approves or declines, batch approve, T-09, T-10

| ID | P | Ref | Role | Request | Expected |
|---|---|---|---|---|---|
| B3-API-81 | P1 | T-09 | CLI | `POST services/{I}/actions/approve-handover` | 200; IN_PROGRESS; history PENDING_CLIENT_APPROVAL→IN_PROGRESS actor CLIENT; FRL sees the service in work |
| B3-API-82 | P1 | T-09 | CLI | `approve-handover` again | 409 `approval_not_pending` |
| B3-API-83 | P1 | T-09 | FRL / ADM | `approve-handover` on a pending service | 403 each |
| B3-API-84 | P1 | T-09 | CLI2 (other client) | `approve-handover` | 404 |
| B3-API-85 | P1 | T-10 | CLI | on I4 (PENDING_CLIENT_APPROVAL) `decline-handover` `{reason: 20 chars}` | 200; I4 back to SUBMITTED (queue); history PENDING_CLIENT_APPROVAL→SUBMITTED reason kept |
| B3-API-86 | P1 | T-10 | CLI | `decline-handover` with 5-char reason; with no reason | 400 `validation_failed` |
| B3-API-87 | P1 | T-10 | ADM / FRL | `decline-handover` | 403 each |
| B3-API-88 | P1 | T-10 | ADM | `GET admin/services/{I4}` | the client's decline reason visible; the freelancer who was declined is not offered I4 again automatically |
| B3-API-89 | P1 | T-09 | CLI | `POST client/handovers/approve` `{serviceIds: [I5, I6, I7]}` all pending | 200; `approved` 3, `failed` 0; each item OK; the three are IN_PROGRESS with one history row each |
| B3-API-90 | P1 | T-09 | CLI | batch with I8 pending, I9 already approved, a random GUID, and a service of CLI2 | 200; per-item results: I8 ok, I9 `approval_not_pending`, GUID and CLI2's service not found / not allowed; `approved` 1, `failed` 3; I8 really IN_PROGRESS (not all-or-nothing) |
| B3-API-91 | P2 | T-09 | CLI | batch with 51 ids; with an empty list | 400 `validation_failed` each |
| B3-API-92 | P1 | T-09 | FRL / ADM / anonymous | `POST client/handovers/approve` | 403, 403, 401 |
| B3-API-93 | P2 | T-09 | CLI | batch with the same id twice | 200; one approval, the second item reported (not a 500) |
| B3-API-94 | P2 | T-09 | CLI | the same batch repeated with the same `Idempotency-Key` | same answer replayed, no extra history rows |

## G9: ratings, admin-only, hide comment, average, `rated` flag (P6M2-8 part 2)

| ID | P | Ref | Role | Request | Expected |
|---|---|---|---|---|---|
| B3-API-95 | P1 | FR-40 | CLI (D COMPLETED) | `GET services/{D}` | `canRate` true, `rated` false |
| B3-API-96 | P1 | FR-40 | CLI | `POST services/{D}/rating` `{stars: 5, comment: "qa-p6m5 great"}` | 201 with receipt; then `GET services/{D}` shows `rated` true and `canRate` false |
| B3-API-97 | P1 | FR-40 | CLI | rate D again | 409 `already_rated` (final, no edit) |
| B3-API-98 | P1 | FR-40 | CLI | rate a service that is DELIVERED or IN_PROGRESS | 409 `service_not_completed` |
| B3-API-99 | P1 | FR-40 | CLI | `stars: 0`, `6`, missing; comment 2001 chars | 400 `validation_failed` each |
| B3-API-100 | P1 | FR-40 | CLI | rate service I (COMPLETED) with `stars: 4` and `comment: null` | 201; no comment stored |
| B3-API-101 | P1 | FR-40 | CLI2 | rate D | 404 |
| B3-API-102 | P1 | FR-40 | FRL / ADM | `POST services/{D}/rating` | 403 each |
| B3-API-103 | P1 | BR | FRL | search `GET services/{D}`, `GET /me`, work list, notifications for `rating`/`stars`/comment text | the freelancer never sees the rating (not in any JSON, field or page) |
| B3-API-104 | P1 | FR-41 | ADM | `GET admin/ratings` and `GET admin/services/{D}/rating` | 200; stars 5, comment text, CLI as author, freelancer FRL |
| B3-API-105 | P1 | FR-41 | CLI / FRL / anonymous | `GET admin/ratings` | 403, 403, 401 |
| B3-API-106 | P1 | FR-41 | ADM | `GET admin/services/{I}/rating` for I rated with no comment | 200 with `comment` null, `commentHidden` false |
| B3-API-107 | P1 | FR-41 | ADM | candidate list for assignment (`GET admin/services/{S}/candidates`) | FRL shows an average and a count computed from the ratings made so far (e.g. (5+4)/2 = 4.5, count 2) |
| B3-API-108 | P1 | **P6M2-8** | ADM | `POST admin/ratings/{ratingId}/hide-comment` `{reason: 20 chars}` (if the contract has no reason body, send none) | 200; `GET admin/services/{D}/rating` shows `comment` null, `commentHidden` true |
| B3-API-109 | P1 | **P6M2-8** | ADM | run the SQL check in the contents page §P6M2-8 after B3-API-108 | **exactly 1** row `RATING_COMMENT_HIDDEN` for that rating (actor ADM); not 0, not 2 |
| B3-API-110 | P1 | decision | ADM | candidates average after hiding | unchanged: 4.5, count 2 (hidden comment's stars still count) |
| B3-API-111 | P1 | FR-41 | ADM | hide the same comment again; hide the comment of rating I (no comment) | 409 `already_hidden`; 409 `no_comment`. The audit row count stays 1 |
| B3-API-112 | P1 | FR-41 | CLI / FRL | `POST admin/ratings/{id}/hide-comment` | 403 each |
| B3-API-113 | P2 | FR-41 | CLI | `GET services/{D}` after hiding | the client's own view still shows `rated` true (the hide is for admin display) |

## G10: history, 409 on wrong status, authorization matrix, reassign

| ID | P | Ref | Role | Request | Expected |
|---|---|---|---|---|---|
| B3-API-114 | P1 | AUD-01 | ADM | `GET services/{D}/history` after the full flow | rows in order: …IN_PROGRESS→DELIVERED→REVISION→DELIVERED→COMPLETED, each with actor, time, from, to, reason where given; nothing missing, no row for extra rounds or deliverable edits |
| B3-API-115 | P1 | AUD-01 | ADM | `GET services/{I}/history` | WAITING_FOR_DESIGN→PENDING_ACCEPTANCE (SYSTEM), →PENDING_CLIENT_APPROVAL, →IN_PROGRESS |
| B3-API-116 | P1 | BR | all roles | a wrong-status call for every B3 action (ask, reply, deliver, request-revision, accept-delivery, approve-handover, decline-handover) on a service in an unrelated status; on a COMPLETED service every action gives `service_final` | 409 with the matching code (`service_not_askable`, `service_not_awaiting_client`, `service_not_in_progress`, `service_not_delivered`, `service_not_delivered`, `approval_not_pending`, `approval_not_pending`); status and history unchanged |
| B3-API-117 | P1 | BR | all | matrix: for each B3 action call it as CLI, FRL, FRL2, ADM and anonymous on a service in the right status | only the allowed role succeeds (ask/deliver: FRL; reply/accept-delivery/request-revision/approve/decline-handover/rating: CLI; extra rounds/hide: ADM); wrong roles 403; non-owner 404 or 403 (record); anonymous 401; status unchanged after every refusal |
| B3-API-118 | P1 | BR-27 | ADM then FRL3 | ADM holds a service with a reason, reassigns to FRL3 | FRL3 `GET services/{S}` sees the hold reason; other freelancers' names hidden |
| B3-API-119 | P1 | DA-02 | FRL (reassigned away) | `GET services/{S}/deliveries`, then `POST deliverables` and `deliver` | read of own delivered rounds 200; writes 403/404/409 (read-only) |
| B3-API-120 | P2 | decision | FRL3 | take over an unfinished draft round of the previous FRL, add a link, deliver | 200; the round is delivered with both freelancers' items |
| B3-API-121 | P2 | BR | ADM | cancel a service with an open question (AWAITING_CLIENT) | CANCELLED; the question is CLOSED (`GET info-requests` status CLOSED) |
| B3-API-122 | P2 | NFR | CLI | two parallel `accept-delivery` calls with the same `version` | one 200, one 409 (`version_conflict` or `service_final`); one history row only |

## Coverage

T-06 59-70 · T-07 64-65 · T-08 71-80 · T-09 81-84, 89-94 · T-10 85-88 · T-11 01-11 · T-12 04-12 · T-13 13-29 · T-14 40-47, 51-53 · T-15 41, 48 · T-16 30-39, 60 · extra rounds 52-58 · ratings 95-113 · P6M2-8 54, 108-111 · authorization 117 · history 114-115.
