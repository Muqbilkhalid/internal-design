# B2 test cases: Projects & workflow core (p5 M5 t1)

Version 1.0 · 2026-12-21 · QA Tester. Plan: [test-plan.md](test-plan.md). Scope: SRS v1.0 **FR-22..FR-35, FR-67, FR-70**, transitions **T-01..T-05, T-17..T-22**
(T-06..T-16 are B3: only their refusal is tested), **BR-04, BR-05, BR-07..BR-09, BR-14, BR-15, BR-17..BR-19, BR-22, BR-27..BR-30**, audit AUD-01/AUD-02, project status
derivation (§4.4), upload security (FR-26), idempotency, and the mobile onboarding language. Sources: `docs/build/p5-m1-verification.md`, `p5-m3-verification.md`,
`p5-m4-verification.md`, contract `docs/architecture/architecture/03-11-5-contract-additions.md` §11.5.8, `docs/api/openapi.json`. **Nothing here has run yet**: every case is
**not run** until the M5 execution task writes the run file `docs/testing/b2-runs/<date>-<env>.md`.

| Part | File | Cases |
|---|---|---|
| 1a | [b2-test-cases/01-api-cases.md](b2-test-cases/01-api-cases.md): B2-API-01..44 (projects, submit, services, FR-27, uploads, references) | 44 |
| 1b | [b2-test-cases/01b-api-cases-workflow.md](b2-test-cases/01b-api-cases-workflow.md): B2-API-45..130 (queue, assign, accept, decline, hold, resume, reassign, cancel, unlink, history, privacy, concurrency, authorization, validation, `PATCH /me`) + coverage map | 86 |
| 2 | [b2-test-cases/02-web-cases.md](b2-test-cases/02-web-cases.md): B2-WEB-01..44 (AR + EN; mapped to the 9 flows of `e2e/b2-client|admin|freelancer.spec.ts` or marked manual / add) | 44 |
| 3 | [b2-test-cases/03-mobile-checklist.md](b2-test-cases/03-mobile-checklist.md): B2-MOB-01..32 manual checklist for the client's Mac | 32 |

Total 206 cases. Transition and route coverage map: `01b-api-cases-workflow.md` §16. B1 regression (B1-API/WEB cases that must still pass) is run from
`docs/testing/b1-test-cases.md` and the smoke script; the M5 run file lists it.

## Conventions

- Same as [B1](b1-test-cases.md): `$API` dev `http://localhost:5189`, staging `:5300`; `$WEB` dev `:5180`, staging `:5301`; API paths start with `/api/v1`; Env **D** dev, **S** staging;
  priority **P1** must pass for B2 acceptance, **P2** should, **P3** nice to have; severity rules in `test-plan/03-entry-exit-severity.md`. **IT** = verified by running the named xUnit test.
- **Test data prefix `qa-p5m5-`**: e-mails `qa-p5m5-<role>-<stamp>@test.local`, full names `qa-p5m5 <role>`, project titles `qa-p5m5 <what>`, made-up mobiles `+9665` + 8 digits, files
  `qa-p5m5-*.png|pdf` and `qa-eicar.txt`. Passwords are generated per run, kept in memory, never written to a file or doc.
- **Accounts per run:** clients `CLI`, `CLI2`; freelancers `FRL` (Designer + Implementer, enabled for the design and implementation services used), `FRL2` (Designer only),
  `FRL3` (a second eligible designer for reassign); admins `ADM` (the dev admin, see below) and, for the parallel case, `ADM2`. Freelancers are created by the admin through the B1
  invitation flow and accept the invitation. The mobile run uses its own client `qa-p5m5-mobile-<stamp>`.
- **Admin password and MFA code:** set a random admin password with `DbTool set-password --email admin@dsr.local --generate` (staging: `DSR_SECRETS_ID=dsr-platform-api-staging`).
  The sign-in sends an e-mail code that the dev sender writes as a file under `%LOCALAPPDATA%\Platform\dev-outbox\email\` (template `admin-mfa`, recipient, data key `code`); take the newest file
  for the recipient. Codes last 5 minutes. The e2e scripts (`npm run e2e:b2:*`) do this themselves and never print the password. Assumption A-1 of B1 still applies to staging (same outbox folder).
- **Getting a service into a status (fixtures):** SUBMITTED = submit a project; WAITING_FOR_DESIGN = implementation linked to a design that is not COMPLETED; PENDING_ACCEPTANCE = `assign`;
  IN_PROGRESS = freelancer `accept`; ON_HOLD = `hold`; CANCELLED = `cancel`. COMPLETED, DELIVERED, REVISION, AWAITING_CLIENT cannot be reached before B3: cases that need them are **IT**.
- **Idempotency:** every submit, add-service and action is sent with a fresh `Idempotency-Key`; cases that test replays say so.
- **Reminder flag (48 h):** no job runs in B2 (B4). To test `reminderDue` set `offer_sent_at` of the qa-p5m5 service back 49 h with psql on `dsr_dev` (never on staging data other than qa rows).
- **Scanner:** the DevStub rejects the EICAR string and files that do not match their type; production refuses to start with it. ClamAV is not tested (cloud).
- **Hidden freelancer check:** search the raw JSON text and the page text for the freelancer's `qa-p5m5` name and e-mail, not only the field that holds it.
- **No Postman collection** exists (p5 M3 open point); the API cases use scripts (`Invoke-WebRequest`) or the xUnit tests.
- **Result vocabulary:** pass, fail (bug id), blocked, not run. Results and bugs go to `docs/testing/b2-runs/<date>-<env>.md` and `bugs/` (M5 execution task).

## Clean-up

Dev: users, projects, services, files and history rows with `qa-p5m5` stay as test evidence until the end of M5, then the QA execution task removes the users and the projects they own
(history rows go with their service; audit rows stay, append-only; uploaded files are removed from the local upload folder). Staging: records stay and are listed in the run file for
go-live clean-up, together with `qa-p5m3-*`, `qa-p3m6/m7-*`, `qa-p3m1-*` and `qa-smoke-*`. The catalog stop/reactivate case (B2-API-23) must end with the service **reactivated**.
Never delete audit or history rows by SQL; the append-only protection (B2-API-107) must keep working.

## Open points and assumptions

- A-B2-1: where a case says "record", the SRS or contract does not fix the detail (for example a 400 or 422 for a missing service on submit); the run records the real answer and the
  Tech Lead decides whether it is a bug.
- A-B2-2: the DRAFT service has a history row on submit (DRAFT to SUBMITTED) per decision M-1 / contract; project drafts have none.
- A-B2-3: hand-over (T-06..T-16), notifications, the reminder job and ratings are not in B2; their cases are in the B3/B4 test files.
