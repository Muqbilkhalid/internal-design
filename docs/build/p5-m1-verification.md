# p5 M1 verification (Backend B2: projects, services, uploads, workflow engine)

Date 2026-12-21. Notes per task: `docs/build/p5-m1-notes.md`. Contract: `docs/architecture/architecture/03-11-5-contract-additions.md` §11.5.8.

## 1. Scope
Client wizard (draft project, services, references, submit), uploads with malware scanning behind `IMalwareScanner`, workflow engine
(`ServiceStateMachine`) with history, project status derivation, admin queue and assign / reassign / hold / resume / cancel / unlink,
freelancer accept / decline, timelines, idempotency, onboarding language. Migration `20261222010000_B2ProjectsFoundation`.
Not in M1: hand-over and T-06..T-16 (B3), notifications, ratings.

## 2. Transitions covered
Unit tests: `B2WorkflowUnitTests` (pure table). Integration (IT): `B2WorkflowApiTests` (W) and `B2M1CoverageApiTests` (C), `B2ProjectsApiTests` (P).

| Transition | Unit test | Integration | 409 / 403 / 400 cases |
|---|---|---|---|
| T-01 / T-02 / FR-27 submit, add to ACTIVE | B2ProjectUnitTests, `Submit_*` | P `Draft_lifecycle_submit_writes_history...`, C `Full_flow_*` | 409 `project_not_draft`, `service_not_draft` (P) |
| T-03 assign | `T03_assign_submitted...`, `T03_409_from_every_other_status_and_403...` | W `Assign_accept_hold...` | 409 `service_not_submitted`, 403 non-admin, 422 `freelancer_not_eligible` |
| T-04 accept | `T04_accept_starts_work...` | W, C `Full_flow_*`, C `Stale_version_*` (idempotent replay) | 409 `offer_not_pending`, 403 admin, 404 not offered |
| T-05 decline | `T05_decline_returns_to_submitted...`, `T05_409_and_reason_rules` | W `Decline_goes_back...` | 400 reason, 404 other freelancer |
| T-17 hold / T-18 resume | `T17_hold_sets_resume_status...`, `T17_T18_409_cases_and_actor_and_reason` | W `Assign_accept_hold...` | 400 reason, 409 `service_not_holdable`, `service_not_on_hold` |
| T-19 client cancel (before work) | `T19_client_cancels_before_work_starts`, `T19_409_after_work_started...` | W `Client_cancels_before_work...`, `Assign_accept_hold...` | 409 `cancel_not_allowed_after_work_started`, 400 `linkedAction` |
| T-20 admin cancel | `T20_admin_cancels_every_non_final_state...`, `T20_409_from_draft_completed_and_cancelled` | W `Assign_accept_hold...` | 409 `service_final` |
| T-21 reassign | `T21_reassign_offers...`, `T21_409_cases_actor_and_reason` | W `Decline_goes_back...` | 422 `same_freelancer`, 409 `service_not_reassignable` |
| T-22 unlink | `T22_unlink_sends_a_waiting_implementation...` | W `Client_cancels_before_work...` (admin unlink) | 400 unlink by client |
| Stale version | | C `Stale_version_...` | 409 `status_changed` |
| Idempotency on an action | | C `Stale_version_...`; P `Idempotency_key_replays...` | replay 200; different body 422 |
| Scanner rejection (EICAR) | `B2ProjectUnitTests` scanner | P upload test | 422 `file_infected`, `file_type_not_allowed` |
| File download by assigned freelancer | | C `Full_flow_*` | unassigned: 403/404; before assignment: 403/404 |
| Client never sees offered name | `Offered_freelancer_is_hidden...` | W `Assign_accept_hold...` | |
| Project status derivation | `Project_status_is_derived_from_services` | W, C | |

## 3. Authorization coverage
`B2M1CoverageApiTests.Every_new_route_refuses_anonymous_users_the_wrong_role_and_other_peoples_records` is data-driven over 27 routes
(all B2 routes): anonymous = 401; each role not allowed = 403; another client or an unassigned freelancer on any route with a project or
service id = 404/403. Earlier role checks remain in W and P.

## 4. Test counts
`dotnet build` green. `dotnet test`: unit 118, architecture 4, integration 154 (was 151; +3 in `B2M1CoverageApiTests`), 0 failed.
Integration uses the native PostgreSQL `dsr_dev` (no Docker); test users `qa-p5m1t3-*` are removed afterwards.

## 5. Migrations and smoke
- dev (`dsr_dev`): `20261222010000_B2ProjectsFoundation` applied; `migrate.ps1 -Environment dev` verify OK (50 tables).
- staging: backed up, migration applied, verify OK, `deploy-api.ps1 -Environment staging` run (the call was cut after 9 min because the started API held the pipe open; the smoke run reaches the API on :5300).
- `scripts/smoke.ps1 -Environment staging`: **PASS 25, FAIL 0, SKIP 10** (manual / mobile cases). Report `docs/testing/smoke/2026-12-21-staging.md`.
- Fixes: `Platform.DbTool verify` and `smoke.ps1` expected 49 tables, now 50 (`idempotency_keys`). The `service_status_history` UPDATE probe now treats a REVOKE denial (42501) and the append-only trigger errors as protected; any other SQLSTATE fails.

## 6. Decisions taken
- Scanner = `DevStub` (ClamAV is not installable here; the `ClamAv` adapter is built and parse-tested; production start-up refuses DevStub).
- Decline reason mandatory (10-1000) per SRS T-05 and `ck_service_assignments__declined`.
- Cancelling a design with waiting implementations needs `linkedAction` `cancel|unlink`; `unlink` is admin only (T-22).
- Hand-over and T-06..T-16 are B3; accepting a hand-over offer returns 409 `transition_not_allowed` until then.
- Onboarding language = existing `PATCH /api/v1/me` `{preferredLanguage}`; B1-API-74 updated to 409 `cannot_deactivate_self`.
- Contract section numbered §11.5.8 because §11.5.7 already holds the 2026-12-21 client decisions.

## 7. Open points
- Notifications (offer sent) and the 48 h reminder job (B4); purge jobs for `idempotency_keys` and files marked for deletion.
- Postman collection not updated for B2; web types regenerated from `openapi.json` in M3.
- DBA review of the B2 migration in M2; ClamAV on the cloud host; real-clamd test.
- Staging deploy: confirm with `Invoke-WebRequest http://localhost:5300/health/ready` that the new build is running (smoke passed against it).
