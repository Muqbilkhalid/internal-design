# B2 API results, part 1: all cases (dev)

Back to [b2-results.md](../b2-results.md). Run 2026-12-21 / 2026-12-22 against dev `http://localhost:5189` with the Node scripts in the QA workspace (`workspace/p5m5`, not in the repo). Cases: [01-api-cases.md](../b2-test-cases/01-api-cases.md), [01b-api-cases-workflow.md](../b2-test-cases/01b-api-cases-workflow.md). Data prefix `qa-p5m5-`. "Note" = the actual answer or evidence; blocked = IT (unit/integration evidence) or not runnable here, with the reason.

| ID | Result | Actual / note |
|---|---|---|
| B2-API-01 | FAIL (P5M5-3) | S4: GET /projects/{id}/history of a DRAFT project answers 404 not_found; the case expects 200 with an empty list. The rest of the case passes (201, DRAFT, reference, canEdit, version). |
| B2-API-02 | PASS |  |
| B2-API-03 | PASS |  |
| B2-API-04 | PASS |  |
| B2-API-05 | PASS |  |
| B2-API-06 | PASS | q matches title; 5/7 paging; q=PRJ- (reference) total 9 |
| B2-API-07 | PASS |  |
| B2-API-08 | PASS | empty title:400validation_failed, title 201:400validation_failed, budget inverted:400validation_failed, negative area:400validation_failed, lat 200:400validation_failed, unknown city:400validation_failed, dup style:201 created=1 |
| B2-API-09 | PASS |  |
| B2-API-10 | PASS |  |
| B2-API-100 | PASS | accept SUBMITTED:404, accept WAITING:404, accept IN_PROGRESS:409, decline IN_PROGRESS:409, unknown action:404 |
| B2-API-101 | PASS |  |
| B2-API-102 | PASS |  |
| B2-API-103 | PASS | client sees STATUS rows only: T-21,T-18,T-17,T-04,T-03,T-03,T-01 |
| B2-API-104 | PASS |  |
| B2-API-105 | PASS |  |
| B2-API-106 | PASS |  |
| B2-API-107 | BLOCKED | needs the application DB role (password is not available to QA); same protection is probed by smoke.ps1 (service_status_history UPDATE: REVOKE/trigger) and integration tests. See Smoke section. |
| B2-API-108 | PASS |  |
| B2-API-109 | PASS |  |
| B2-API-11 | PASS | history from=null to=SUBMITTED code=T-01 |
| B2-API-110 | PASS |  |
| B2-API-111 | PASS | new offered freelancer hidden everywhere; the previous freelancer (who had accepted) still appears on the T-04 history row of the client view: yes |
| B2-API-112 | PASS |  |
| B2-API-113 | PASS |  |
| B2-API-114 | PASS | no version: 200 |
| B2-API-115 | PASS |  |
| B2-API-116 | PASS |  |
| B2-API-117 | PASS (re-test after fix, 2026-12-22; P5M5-2 fixed) | re-test: 200 + 409 `status_changed`, 1 assignment row. Original failure: two parallel `assign` calls with the same version: one 200, the other **500 internal_error** (7 of 7 runs; same freelancer too); dev answer `detail` contains the .NET/Npgsql exception text. Final state is consistent (one assignment). |
| B2-API-118 | PASS |  |
| B2-API-119 | PASS | 30 routes all 401 |
| B2-API-12 | PASS |  |
| B2-API-120 | PASS | 10 routes all 403 |
| B2-API-121 | PASS | 17 routes all 403 |
| B2-API-122 | PASS | 12 routes all 403 |
| B2-API-123 | PASS | CLI2 404/404/404/404/404/404/404/404/404/404/404; FRL2 404/404/404/404/404 |
| B2-API-124 | PASS |  |
| B2-API-125 | PASS | garbled 401,401,401; deactivated token offers 401unauthenticated, /me 401; expired token not run |
| B2-API-126 | PASS |  |
| B2-API-127 | PASS | create malformed json:400validation_failed, add service null body:400validation_failed, reference wrong content type:415request_failed, assign empty body:400validation_failed, decline malformed:400validation_failed, bad id format:404not_found, unknown guid:404 |
| B2-API-128 | PASS |  |
| B2-API-129 | FAIL (P5M5-4) | FR and empty language: 400 validation_failed; lower case `ar` accepted (200, stored as AR); body without `preferredLanguage` accepted 200 (openapi says required). |
| B2-API-13 | PASS | 400 validation_failed |
| B2-API-130 | PASS | code project_not_draft is the same in ar and en; the title text is English in both (error text is not localized by Accept-Language; clients map the code). |
| B2-API-14 | PASS | add accepted, submit 400 validation_failed |
| B2-API-15 | PASS |  |
| B2-API-16 | PASS | propertyTypeId:400validation_failed DRAFT; cityId:400validation_failed DRAFT; totalAreaM2:400validation_failed DRAFT; requirements:400validation_failed DRAFT |
| B2-API-17 | PASS | second submit 409 project_not_draft; DELETE 409 project_not_draft; PUT on an ACTIVE project **before work starts is 200** (allowed by FR-26; the case text was outdated); after the freelancer accepted, PUT is 409 project_edit_locked. |
| B2-API-18 | PASS |  |
| B2-API-19 | PASS |  |
| B2-API-20 | PASS |  |
| B2-API-21 | PASS |  |
| B2-API-22 | PASS |  |
| B2-API-23 | PASS |  |
| B2-API-24 | PASS | other project:422design_link_invalid, other client:422design_link_invalid, implementation:422design_link_invalid, cancelled:422design_link_invalid |
| B2-API-25 | PASS |  |
| B2-API-26 | PASS | delete DRAFT 204; delete SUBMITTED 409 service_not_draft; PUT on a SUBMITTED service before assignment 200 (allowed); after accept PUT 409 project_edit_locked (the project lock answers first, so service_not_editable was not seen). |
| B2-API-27 | PASS | history from=null to=SUBMITTED |
| B2-API-28 | PASS |  |
| B2-API-29 | PASS |  |
| B2-API-30 | PASS |  |
| B2-API-31 | PASS |  |
| B2-API-32 | PASS | other client's file 400validation_failed; wrong purpose 400validation_failed |
| B2-API-33 | PASS (re-test after fix, 2026-12-22; P5M5-1 fixed) | re-test: 201, `scanStatus` CLEAN, `purpose` PROJECT_REFERENCE. Original note: upload 201, but the DTO has scanStatus="clean" and purpose="project_reference" in lower case; openapi and the mobile constants (`ScanStatuses.clean = CLEAN`) expect upper case. Counted as pass for the API behaviour; bug P5M5-1. |
| B2-API-34 | PASS |  |
| B2-API-35 | PASS |  |
| B2-API-36 | PASS | .txt: 422file_type_not_allowed; pdf+EICAR: 422file_infected |
| B2-API-37 | PASS |  |
| B2-API-38 | PASS |  |
| B2-API-39 | PASS | 400validation_failed, 400validation_failed, 400validation_failed, 400validation_failed |
| B2-API-40 | PASS | draft delete 204; ACTIVE add 201, delete 204 |
| B2-API-41 | PASS | meta:200/404/401 url:200/404/401 content:200/404/401 cd=attachment |
| B2-API-42 | PASS | before 404; offered 200; accepted 200 |
| B2-API-43 | PASS | signed fetch 200; tampered 400 |
| B2-API-44 | PASS | ids distinct |
| B2-API-45 | PASS |  |
| B2-API-46 | PASS |  |
| B2-API-47 | PASS |  |
| B2-API-48 | PASS |  |
| B2-API-49 | BLOCKED | reminderDue=false for a fresh offer (verified over HTTP). The 49 h path could not be set: the QA psql role has no USAGE on schema app (permission denied). IT (unit/integration evidence): B2WorkflowUnitTests (ReminderDue). |
| B2-API-50 | PASS |  |
| B2-API-51 | PASS |  |
| B2-API-52 | PASS | designer-only for implementation:422freelancer_not_eligible, deactivated:422freelancer_not_eligible, client id:422freelancer_not_eligible, unknown id:422freelancer_not_eligible |
| B2-API-53 | PASS | PENDING:409service_not_submitted, IN_PROGRESS:409service_not_submitted, ON_HOLD:409service_not_submitted, CANCELLED:409service_final, DRAFT:404not_found |
| B2-API-54 | PASS |  |
| B2-API-55 | PASS |  |
| B2-API-56 | PASS |  |
| B2-API-57 | PASS |  |
| B2-API-58 | PASS |  |
| B2-API-59 | PASS |  |
| B2-API-60 | PASS |  |
| B2-API-61 | PASS |  |
| B2-API-62 | PASS |  |
| B2-API-63 | PASS | missing:400validation_failed, 9 chars:400validation_failed, spaces:400validation_failed, 1001:400validation_failed, 1000:200, still pending before: PENDING_ACCEPTANCE |
| B2-API-64 | PASS |  |
| B2-API-65 | PASS |  |
| B2-API-66 | PASS | old FRL accept after reassign: 404not_found |
| B2-API-67 | PASS |  |
| B2-API-68 | PASS | missing:400validation_failed, 9:400validation_failed, 1001:400validation_failed |
| B2-API-69 | PASS | SUBMITTED:409service_not_holdable, PENDING_ACCEPTANCE:409service_not_holdable, WAITING_FOR_DESIGN:409service_not_holdable, ON_HOLD:409service_not_holdable, CANCELLED:409service_final |
| B2-API-70 | PASS |  |
| B2-API-71 | PASS |  |
| B2-API-72 | PASS |  |
| B2-API-73 | BLOCKED | IT (unit/integration evidence): AWAITING_CLIENT, DELIVERED, REVISION do not exist before B3; B2WorkflowUnitTests T17_hold_sets_resume_status... covers it. Not run over HTTP. |
| B2-API-74 | PASS |  |
| B2-API-75 | PASS |  |
| B2-API-76 | PASS | no reason:400validation_failed, 9 chars:400validation_failed, no freelancerId:400validation_failed |
| B2-API-77 | PASS |  |
| B2-API-78 | PASS |  |
| B2-API-79 | PASS | SUBMITTED:409service_not_reassignable, WAITING_FOR_DESIGN:409service_not_reassignable, CANCELLED:409service_final |
| B2-API-80 | PASS |  |
| B2-API-81 | FAIL (P5M5-5) | the new freelancer sees only the rows since the offer (2 of 8 rows the admin sees); the case expects the full history (BR-27). Needs a decision. |
| B2-API-82 | PASS |  |
| B2-API-83 | PASS |  |
| B2-API-84 | PASS |  |
| B2-API-85 | PASS |  |
| B2-API-86 | PASS | CLI missing:400validation_failed, CLI 9:400validation_failed, CLI 1001:400validation_failed, ADM missing:400validation_failed, ADM 9:400validation_failed, ADM 1001:400validation_failed |
| B2-API-87 | PASS | IN_PROGRESS:200CANCELLED, ON_HOLD:200CANCELLED, PENDING:200CANCELLED, SUBMITTED:200CANCELLED |
| B2-API-88 | PASS | ADM cancel:409service_final, CLI cancel:409service_final, ADM assign:409service_final, ADM hold:409service_final, ADM reassign:409service_final, FRL accept:404not_found |
| B2-API-89 | PASS | client 404, admin 404 (draft service cannot be cancelled; records the code) |
| B2-API-90 | PASS |  |
| B2-API-91 | PASS |  |
| B2-API-92 | PASS | client unlink 400validation_failed; bogus 400validation_failed |
| B2-API-93 | PASS |  |
| B2-API-94 | PASS |  |
| B2-API-95 | PASS | not waiting:409service_not_waiting_for_design, no reason:400validation_failed, client:403 |
| B2-API-96 | PASS |  |
| B2-API-97 | PASS |  |
| B2-API-98 | BLOCKED | IT (unit/integration evidence): B2WorkflowUnitTests Project_status_is_derived_from_services; COMPLETED needs T-16 (B3). CANCELLED and ACTIVE derivation run over HTTP in 96/97. |
| B2-API-99 | BLOCKED | IT (unit/integration evidence): no HTTP way to create a hand-over offer before B3; covered by B2WorkflowUnitTests (hand-over accept returns transition_not_allowed). |
