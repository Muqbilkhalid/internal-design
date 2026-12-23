# B3 test cases, part 1a: API cases B3-API-01..58 (groups G1..G5)

Back to [b3-test-cases.md](../b3-test-cases.md). Part 1b: [01b-api-cases-handover-rating.md](01b-api-cases-handover-rating.md) (B3-API-59..120). Paths start with `/api/v1`; `S` = service id, `V` = current `version`;
every action is sent with a fresh `Idempotency-Key` and `{version: V}` unless the case says otherwise. Fixture names (CLI, FRL, D, I, ...) are defined in the contents page §Fixtures.
Priority P1 must pass. Expected = HTTP status and, for errors, the `code` of the problem answer. Nothing here has run: every case is **not run** until t2b writes `b3-results.md`.

Columns: ID · P · Ref · Role · Request · Expected.

## G1: ask and reply (AWAITING_CLIENT), T-11, T-12

| ID | P | Ref | Role | Request | Expected |
|---|---|---|---|---|---|
| B3-API-01 | P1 | T-11 | FRL (D, IN_PROGRESS) | `POST services/{D}/actions/ask` `{question: 25 chars}` | 200; status AWAITING_CLIENT; `needsMyAction` true for CLI; a history row IN_PROGRESS→AWAITING_CLIENT with the question as reason |
| B3-API-02 | P1 | T-11 | FRL | `GET services/{D}/info-requests` | 200; one item, status OPEN, `question` as sent, `answer` null |
| B3-API-03 | P1 | T-11 | CLI | `GET services/{D}/info-requests` | 200; same item visible to the owner |
| B3-API-04 | P1 | T-12 | CLI | `POST …/actions/reply` `{text: "qa-p6m5 answer", version}` | 200; status back to IN_PROGRESS; history row AWAITING_CLIENT→IN_PROGRESS |
| B3-API-05 | P1 | T-12 | FRL | `GET …/info-requests` | item ANSWERED with `answer`, `answeredAt` |
| B3-API-06 | P2 | T-11 | FRL (D) | `ask` with a 5-char question | 400 `validation_failed` (10–1000) |
| B3-API-07 | P2 | T-11 | FRL (D) | `ask` with 1001 chars | 400 `validation_failed` |
| B3-API-08 | P1 | T-11 | FRL (D, AWAITING_CLIENT) | `ask` again | 409 `service_not_askable` |
| B3-API-09 | P2 | T-12 | CLI (D, IN_PROGRESS) | `reply` when nothing was asked | 409 `service_not_awaiting_client` |
| B3-API-10 | P2 | T-12 | CLI (D, AWAITING_CLIENT) | `reply` with empty text, then 5001 chars | 400 `validation_failed` both |
| B3-API-11 | P2 | T-11 | FRL (service with a delivered round, DELIVERED) | `ask` from DELIVERED (SRS T-11: ask only from IN_PROGRESS or REVISION), then `reply` | `ask` 409 `service_not_askable`; `reply` 409 `service_not_awaiting_client`; status unchanged |
| B3-API-12 | P2 | NFR | CLI | repeat the same `reply` with the same `Idempotency-Key` | the second answer equals the first (replay), no second history row |

## G2: deliveries, files and links, rounds, T-13 (T-15 re-delivery in G4)

| ID | P | Ref | Role | Request | Expected |
|---|---|---|---|---|---|
| B3-API-13 | P1 | T-13 | FRL (D, IN_PROGRESS) | `POST services/{D}/deliverables` `{type: LINK, url: https://example.com/qa-p6m5, title}` | 201; draft deliverable in round 1 |
| B3-API-14 | P1 | T-13 | FRL | upload `qa-p6m5-plan.pdf` through the B2 upload flow, attach with `POST …/deliverables` `{fileId}` | 201; deliverable type FILE with name and size |
| B3-API-15 | P1 | FR-37 | CLI | `GET services/{D}/deliveries` while the round is a draft | 200; no draft round or deliverable in the list (drafts private) |
| B3-API-16 | P1 | FR-37 | CLI | `GET /files/{fileId}/url` for the draft file | 403 or 404 (draft stays private); record which |
| B3-API-17 | P2 | T-13 | FRL | `DELETE services/{D}/deliverables/{linkId}` (draft) | 204 (or 200); the link is gone from the FRL's draft |
| B3-API-18 | P2 | T-13 | FRL | `deliverables` with `url: javascript:alert(1)` and `url: ftp://x` | 400 `validation_failed` (http/https only; record if the contract differs) |
| B3-API-19 | P1 | T-13 | FRL | `POST …/actions/deliver` with no deliverable in the round | 400 `deliverables_required` / `validation_failed`; status unchanged |
| B3-API-20 | P1 | T-13 | FRL (D) | add one link and one file, then `deliver` | 200; status DELIVERED; `revisionsLeft` 3; history IN_PROGRESS→DELIVERED; `needsMyAction` true for CLI |
| B3-API-21 | P1 | FR-37 | CLI | `GET …/deliveries` | 200; rounds newest first (FR-66); round 1 with both deliverables |
| B3-API-22 | P1 | FR-37 | CLI | `GET /files/{fileId}/url` for the delivered file | 200 with a download link |
| B3-API-23 | P1 | T-13 | FRL | `DELETE …/deliverables/{id}` after delivery | 409 `deliverable_frozen` |
| B3-API-24 | P1 | T-13 | FRL | `POST …/deliverables` after delivery (status DELIVERED) | 409 `service_not_deliverable` |
| B3-API-25 | P2 | T-13 | FRL | `deliver` again while DELIVERED | 409 `service_not_in_progress` |
| B3-API-26 | P2 | T-13 | FRL2 (not assigned) | `POST …/deliverables` and `deliver` on D | 403 or 404 (record; no data leak) |
| B3-API-27 | P2 | T-13 | FRL (D) | `deliver` from ON_HOLD (admin held it) | 409 `service_not_in_progress` |
| B3-API-28 | P2 | FR-37 | CLI2 (other client) | `GET services/{D}/deliveries` | 404 |

## G3: implementation delivery (site hand-over) and accepting, T-13, T-16

"Site hand-over" is read here as the delivery of an implementation service (type I) to the client; there is no separate site hand-over endpoint in B3 (assumption A-B3-2).

| ID | P | Ref | Role | Request | Expected |
|---|---|---|---|---|---|
| B3-API-29 | P1 | T-13 | FRL (I, IN_PROGRESS) | attach a LINK (site photos) and `deliver` | 200; DELIVERED; round 1 on I |
| B3-API-30 | P1 | T-16 | CLI | `POST …/actions/accept-delivery` on I | 200; status COMPLETED; history DELIVERED→COMPLETED actor CLIENT |
| B3-API-31 | P1 | T-16 | CLI | `accept-delivery` again | 409 `service_final` |
| B3-API-32 | P1 | T-16 | CLI | accept D after round 1 | 200; D COMPLETED; `canRate` true for CLI |
| B3-API-33 | P1 | T-16 | CLI | `accept-delivery` on a service in IN_PROGRESS | 409 `service_not_delivered` |
| B3-API-34 | P1 | T-16 | ADM | `accept-delivery` on a DELIVERED service | 403 (no admin acceptance on the client's behalf) |
| B3-API-35 | P1 | T-16 | FRL | `accept-delivery` on own DELIVERED service | 403 |
| B3-API-36 | P2 | T-16 | CLI | accept with a stale `version` | 409 `status_changed` (the platform code for every stale version) |
| B3-API-37 | P1 | FR-34 | CLI | `GET projects/{P}` after all services COMPLETED | project status COMPLETED (derived §4.4) |
| B3-API-38 | P2 | T-16 | CLI | `GET services/{D}/deliveries` after COMPLETED | rounds stay readable, files still downloadable |
| B3-API-39 | P2 | BR | FRL | `deliverables` POST/DELETE on a COMPLETED service | 409 `service_not_deliverable` / `deliverable_frozen` |

## G4: request revision, rounds and the limit of 3, T-14, T-15

| ID | P | Ref | Role | Request | Expected |
|---|---|---|---|---|---|
| B3-API-40 | P1 | T-14 | CLI (new D2 DELIVERED) | `POST …/actions/request-revision` `{reason: 20 chars}` | 200; status REVISION; `revisionsLeft` 2; history DELIVERED→REVISION with the reason; `needsMyAction` true for FRL |
| B3-API-41 | P1 | T-15 | FRL | add a link, `deliver` | 200; DELIVERED; round 2 listed first (newest first); round 1 unchanged |
| B3-API-42 | P1 | T-14 | CLI | revision 2 then FRL delivers round 3 | REVISION, `revisionsLeft` 1; round 3 present |
| B3-API-43 | P1 | T-14 | CLI | revision 3, FRL delivers round 4 | `revisionsLeft` 0; four rounds in the list |
| B3-API-44 | P1 | T-14 | CLI | a 4th revision request | 409 `revision_limit_reached`; status stays DELIVERED |
| B3-API-45 | P2 | T-14 | CLI | revision with a 5-char reason; with 1001 chars | 400 `validation_failed` |
| B3-API-46 | P1 | T-14 | CLI (service IN_PROGRESS) | `request-revision` | 409 `service_not_delivered` |
| B3-API-47 | P1 | T-14 | FRL / ADM | `request-revision` | 403 each |
| B3-API-48 | P2 | T-15 | FRL (REVISION) | `deliver` with no new deliverable | 400 `deliverables_required` |
| B3-API-49 | P2 | T-15 | FRL (COMPLETED service) | `deliver` after the client accepted | 409 `service_final` or `service_not_in_progress` (record which) |
| B3-API-50 | P2 | T-14 | FRL (reassigned away, see G10) | `GET deliveries` of own earlier rounds | 200 read-only (decision 2026-12-22) |

## G5: admin extra revision rounds and audit (P6M2-8, part 1)

Use a service D3 that already used all 3 revisions (state of B3-API-44).

| ID | P | Ref | Role | Request | Expected |
|---|---|---|---|---|---|
| B3-API-51 | P1 | BR-14 | CLI (D3) | `request-revision` at the limit | 409 `revision_limit_reached` |
| B3-API-52 | P1 | BR-14 | ADM | `POST admin/services/{D3}/revisions` `{count: 2, reason: 20 chars}` | 200; `revisionsLeft` 2 |
| B3-API-53 | P1 | BR-14 | CLI (D3) | `request-revision` | 200; REVISION; `revisionsLeft` 1 |
| B3-API-54 | P1 | **P6M2-8** | ADM | run the SQL check in the contents page §P6M2-8 after B3-API-52 | **exactly 1** row `EXTRA_REVISIONS_GRANTED` for D3 (actor ADM, reason in details); not 0, not 2 |
| B3-API-55 | P2 | BR-14 | ADM | `count: 0`, `count: 6`, `count: -1` | 400 `validation_failed` each; `count: 5` and `count: 1` accepted (200) |
| B3-API-56 | P2 | BR-14 | ADM | `reason` of 5 chars; 1001 chars | 400 `validation_failed` |
| B3-API-57 | P1 | BR-14 | CLI / FRL | `POST admin/services/{D3}/revisions` | 403 each |
| B3-API-58 | P2 | BR-14 | ADM | grant on a SUBMITTED service (work not started) | 409 `service_not_started`; and anonymous call: 401 |

Next: [01b](01b-api-cases-handover-rating.md).
