# B2 test cases, part 1a: API, projects, services, uploads (B2-API-01..44)

Back to [b2-test-cases.md](../b2-test-cases.md) (conventions, prefix `qa-p5m5-`, outbox, clean-up). Continues in
[01b-api-cases-workflow.md](01b-api-cases-workflow.md) (B2-API-45..). Black-box HTTP; problem+json errors carry a `code`. Env: **D** dev, **S** staging.
**IT** = verified by the named xUnit test only. Result before execution: not run.
Shorthand: `CLI` = qa-p5m5 client, `CLI2` = a second qa-p5m5 client, `FRL` = freelancer with roles Designer + Implementer, enabled for the used catalog services,
`FRL2` = freelancer with Designer only, `ADM` = admin (after MFA), `ANON` = no token. `D-svc` / `I-svc` = an active design / implementation catalog service
(`GET /catalog/services`; `I-svc-nd` = implementation that does not need a design, `I-svc-rd` = one with designRequirement `Required`). `Idem` = header `Idempotency-Key: <new guid>`.

## 1. Project draft: create, read, update, delete (FR-22..FR-25)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-01 | P1 | FR-22 | CLI | `POST /projects` with only `{title: "qa-p5m5 villa"}` | 201 `ProjectDetailDto`: status DRAFT, `reference` set, `canEdit` true, `services` empty, `version` present. No history row (`GET /projects/{id}/history` empty, "entering DRAFT writes no history") | D,S |
| B2-API-02 | P1 | FR-22 | CLI | `POST /projects` with all 17 fields (property type, city from lookups, 2 spaces with `areaM2`, 2 style ids, budget from <= to, future completion date) | 201; every field returned as sent; lookups resolved to AR/EN names | D,S |
| B2-API-03 | P1 | FR-22 | CLI | `GET /projects/{id}` for the draft | 200 same data; `services`, `references` arrays present | D,S |
| B2-API-04 | P1 | FR-22 | CLI | `PUT /projects/{id}` change title and add a space; read again | 200; changes saved; `version` changed | D,S |
| B2-API-05 | P1 | FR-22 | CLI | `DELETE /projects/{id}` on a draft, then `GET` it | 204; GET 404; not in the list | D,S |
| B2-API-06 | P2 | FR-22 | CLI | `GET /projects?status=DRAFT&q=qa-p5m5&page=1&pageSize=5` with 7 projects | `PagedResult` 5 items, `totalCount` 7; only the client's own; `q` matches reference or title (record which) | D,S |
| B2-API-07 | P2 | FR-22 | CLI | `GET /projects?status=ACTIVE` and `status=COMPLETED`; `status=BOGUS` | only matching projects; unknown value 400 `validation_failed` | D |
| B2-API-08 | P1 | FR-22 | CLI | `POST` with empty title, title 201 chars, `budgetFromSar` > `budgetToSar`, negative area, `locationLat` 200, unknown `cityId`, duplicate style id | each 400 `validation_failed` with a field error (unknown lookup id may be 422: record); nothing created | D,S |
| B2-API-09 | P2 | FR-22 | CLI | Create with an Arabic title (with harakat) and an emoji in `requirements` | 201; text returned unchanged | D |
| B2-API-10 | P1 | BR-17 | CLI2 | `GET`, `PUT`, `DELETE /projects/{id}` of CLI's project | 404 each (not 403) | D,S |

## 2. Submit (T-01, T-02, BR-05, BR-08)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-11 | P1 | T-01 | CLI | Draft with D-svc added (`POST /projects/{id}/services`); `POST .../submit` with Idem | 200; project ACTIVE; service SUBMITTED; service history has a row from DRAFT to SUBMITTED by CLI with a timestamp (record exact from/to the API returns) | D,S |
| B2-API-12 | P1 | T-02 | CLI | Draft with D-svc and an implementation `I-svc-rd` whose `linkedDesignServiceId` = the design; submit | design SUBMITTED, implementation WAITING_FOR_DESIGN (history DRAFT to WAITING_FOR_DESIGN); project ACTIVE | D,S |
| B2-API-13 | P1 | BR-05 | CLI | Submit a draft with no services | 400 or 422 with a code and message (record); project stays DRAFT | D,S |
| B2-API-14 | P1 | BR-08 | CLI | `I-svc-rd` with no link and no `attachedDesignFileIds` | refused at add or at submit (422 `design_link_invalid` or 400, record); no service left in a wrong status | D,S |
| B2-API-15 | P2 | BR-08 | CLI | `I-svc-rd` with `attachedDesignFileIds` = one CLEAN `CLIENT_DESIGN` file; submit | accepted; the service is SUBMITTED (does not wait) | D |
| B2-API-16 | P1 | FR-23 | CLI | Submit with property type, city, area, requirements missing (one run each) | 400 `validation_failed` naming the missing field; project stays DRAFT | D,S |
| B2-API-17 | P1 | FR-23 | CLI | Submit the ACTIVE project again (new Idem), then `PUT` and `DELETE` it | submit 409 `project_not_draft`; PUT 409 `project_edit_locked` (record any allowed limited edit); DELETE 409 `project_not_draft` | D,S |
| B2-API-18 | P1 | T-01 | CLI | Submit twice with the **same** Idem key | second answer replays the first (200, same body); one set of history rows | D,S |
| B2-API-19 | P2 | FR-23 | CLI | Same Idem key with a different project id/body | 422 `idempotency_key_reused` | D |
| B2-API-20 | P1 | BR-17 | FRL, ADM | `POST /projects`, `PUT`, `DELETE`, `submit` as freelancer and as admin | 403 each (client-only routes) | D,S |

## 3. Services in a project (FR-24..FR-27, BR-05, BR-07, BR-08)

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-21 | P1 | FR-24 | CLI | Add D-svc only, then I-svc-nd only, then both, in separate drafts | 201 `ServiceSummaryDto` status DRAFT, no freelancer | D,S |
| B2-API-22 | P1 | BR-05 | CLI | Add the same catalog service twice to one project | 422 `service_already_requested` | D,S |
| B2-API-23 | P1 | BR-07 | CLI, ADM | ADM stops a catalog service (`/admin/catalog/services/{id}/stop`); CLI adds it; ADM reactivates; CLI adds again. A service requested before the stop | stopped: 422 `catalog_service_invalid`; after reactivate 201; earlier request unaffected | D |
| B2-API-24 | P1 | BR-08 | CLI | `linkedDesignServiceId` of: another project's design, CLI2's service, an implementation service, a CANCELLED design | each 422 `design_link_invalid` | D,S |
| B2-API-25 | P2 | FR-24 | CLI | `PUT /projects/{id}/services/{sid}` change `note`; set, then clear (null) `linkedDesignServiceId` on a DRAFT service | 200; link cleared on null | D |
| B2-API-26 | P2 | FR-24 | CLI | `DELETE /projects/{id}/services/{sid}` on a DRAFT service; then on a SUBMITTED one; `PUT` on a SUBMITTED one | 204; 409 `service_not_draft`; PUT 409 `service_not_editable` | D,S |
| B2-API-27 | P1 | FR-27 | CLI | ACTIVE project; `POST .../services` I-svc-nd with Idem | 201; status **SUBMITTED at once** (no second submit); history null/DRAFT to SUBMITTED by CLI; project stays ACTIVE | D,S |
| B2-API-28 | P1 | FR-27, T-02 | CLI | ACTIVE project with a design not COMPLETED; add an implementation linked to it | 201; WAITING_FOR_DESIGN | D |
| B2-API-29 | P1 | §4.4 | CLI | Add a service to a CANCELLED project (all services cancelled first) | 422 `project_closed` | D |
| B2-API-30 | P2 | FR-27 | CLI | Add a service twice with the same Idem key | one service; second call replays | D |
| B2-API-31 | P2 | BR-17 | CLI2 | `POST /projects/{id}/services` into CLI's project | 404 | D,S |
| B2-API-32 | P2 | FR-24 | CLI | `note` of 2001 chars; `attachedDesignFileIds` with CLI2's file or a `PROJECT_REFERENCE` file | 400 `validation_failed`; file case 422 `file_not_ready` or 404 (record) | D |

## 4. Files, uploads and references (FR-26; scanner = DevStub)

Test files: small PNG, PDF, a text file renamed `.png`, an `.exe`, the standard EICAR antivirus test string saved as `qa-eicar.txt`
(harmless; DevStub rejects it; if the QA machine's antivirus deletes it, mark "not run"), a generated file of 50 MB + 1 byte (never committed).

| ID | P | Ref | Role | Case: steps | Expected | Env |
|---|---|---|---|---|---|---|
| B2-API-33 | P1 | FR-26 | CLI | `POST /files` multipart `file` = PNG, `purpose` = `PROJECT_REFERENCE` | 201 `FileDto`: `scanStatus` CLEAN, name, size, content type | D,S |
| B2-API-34 | P1 | FR-26 | CLI | Upload the `.exe`; upload the text file named `.png` | 422 `file_type_not_allowed` (content checked, not only the name); nothing stored | D,S |
| B2-API-35 | P1 | FR-26 | CLI | Upload the 50 MB + 1 byte file | 422 `file_too_large` (no 500, no connection reset) | D |
| B2-API-36 | P1 | FR-26 | CLI | Upload `qa-eicar.txt` | 422 `file_infected`; the file is not readable afterwards | D,S |
| B2-API-37 | P2 | FR-26 | CLI | Upload with missing `purpose`, `purpose` = `INVALID`, no file part | 400 `validation_failed` | D |
| B2-API-38 | P1 | FR-26 | CLI | `POST /projects/{id}/references` {fileId, title, note}, then {url: `https://example.com/x`} | 201 `ReferenceDto` each; both listed in `GET /projects/{id}` | D,S |
| B2-API-39 | P1 | FR-26 | CLI | Reference with `url` `http://example.com`, `javascript:alert(1)`, with both `fileId` and `url`, with neither | 400 `validation_failed` each (https only; exactly one of the two) | D,S |
| B2-API-40 | P2 | FR-26 | CLI | `DELETE /projects/{id}/references/{rid}` in a DRAFT, then in an ACTIVE project | DRAFT 204; ACTIVE 204 or 409 (record the rule) | D |
| B2-API-41 | P1 | NFR | CLI, CLI2, ANON | `GET /files/{id}`, `/url`, `/content` by owner, by CLI2, by ANON | owner 200 (content has `Content-Disposition: attachment`); CLI2 403 or 404; ANON 401 | D,S |
| B2-API-42 | P1 | BR-17 | FRL | Same reference file before FRL has an offer, while offered, after FRL accepts (B2-API-58) | before: 403/404; while offered: record (the brief is visible, so 200 expected); after accept: 200 | D |
| B2-API-43 | P2 | NFR | CLI | `GET /files/{id}/url`, then open the URL, then change one character of its signature | 200 `DownloadLinkDto` with `expiresAt` in the future; URL downloads; altered URL refused (401/403) | D |
| B2-API-44 | P3 | NFR | CLI | Upload the same PNG twice | two usable ids (or one deduplicated; record) | D |
