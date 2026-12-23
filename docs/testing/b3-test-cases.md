# B3 test cases: Delivery & hand-over (p6 M5 t2a)

Version 1.0 · 2026-12-22 · QA Tester. Scope: transitions **T-06..T-16**, admin extra revision rounds, deliverables, ratings, history and authorization of the B3 endpoints. Sources: `docs/build/p6-m1-verification.md`, `p6-m3-verification.md`, `p6-m4-verification.md`, `docs/database/reviews/2026-12-22-p6-m2.md` (P6M2-8). Format as [B2](b2-test-cases.md). **Nothing here has run yet**: every case is **not run** until t2b writes `b3-results.md`.

| Part | File | Cases |
|---|---|---|
| 1a | [b3-test-cases/01-api-cases.md](b3-test-cases/01-api-cases.md): B3-API-01..58 (G1 ask/reply, G2 deliveries, G3 implementation delivery + accept, G4 revisions, G5 extra rounds + P6M2-8) | 58 |
| 1b | [b3-test-cases/01b-api-cases-handover-rating.md](b3-test-cases/01b-api-cases-handover-rating.md): B3-API-59..122 (G6 release + auto offer, G7 freelancer accept/decline, G8 client approve/decline/batch, G9 ratings, G10 history, 409s, authorization) | 64 |
| 3 | [b3-test-cases/03-mobile-checklist.md](b3-test-cases/03-mobile-checklist.md): B3-MOB-01..22 manual checklist for the client's Mac | 22 |

Total 144 cases (122 API, 22 mobile). Web (Playwright) cases are planned in t3.

## Run groups (t2b runs one group at a time, in this order; later groups use data of earlier ones)

| Group | Cases | Count | Needs |
|---|---|---|---|
| G1 ask / reply | B3-API-01..12 | 12 | fixture D in IN_PROGRESS |
| G2 deliveries | 13..28 | 16 | D, FRL2, CLI2 |
| G3 implementation delivery, accept | 29..39 | 11 | I in IN_PROGRESS (admin-assigned), project of D and I |
| G4 revisions | 40..50 | 11 | new design D2, D3 reaches the limit |
| G5 extra rounds, P6M2-8 part 1 | 51..58 | 8 | D3 at the limit, ADM |
| G6 release and auto offer | 59..70 | 12 | D+I (FRL), DX+IX (FRL2) |
| G7 freelancer accept / decline | 71..80 | 10 | offers I, I3 |
| G8 client approve / decline / batch | 81..94 | 14 | I4..I9 hand-overs |
| G9 ratings, P6M2-8 part 2 | 95..113 | 19 | COMPLETED D and I |
| G10 history, 409, authorization | 114..122 | 9 | all of the above |

## Conventions

- `$API` dev `http://localhost:5189` (this task runs on **dev**; staging :5300 only for the smoke); paths start with `/api/v1`. Priority P1 must pass for B3 acceptance, P2 should. Severity rules: `test-plan/03-entry-exit-severity.md`. Result vocabulary: pass, fail (bug id), blocked, not run.
- **Test data prefix `qa-p6m5-`**: e-mails `qa-p6m5-<role>-<stamp>@test.local`, names `qa-p6m5 <role>`, project titles `qa-p6m5 <what>`, made-up mobiles `+9665` + 8 digits, files `qa-p6m5-*.pdf|png`. Passwords are generated per run, kept in memory, never written to a file or doc.
- **Fixtures:** clients `CLI`, `CLI2`; freelancers `FRL` (Designer + Implementer, enabled for the design and implementation services used), `FRL2` (Designer only), `FRL3` (second eligible freelancer); admin `ADM` (dev admin). Freelancers are created through the B1 invitation flow. Build services with the B2 flow: submit a project with a design and a linked implementation, admin assigns the design to FRL, FRL accepts (IN_PROGRESS). A service is "in a status" through the real actions only, never by SQL (except the reminder time).
- **Admin password and MFA code:** as in [B2 conventions](b2-test-cases.md#conventions): `DbTool set-password --email admin@dsr.local --generate`; the sign-in e-mail code is the newest `admin-mfa` file for the recipient under `%LOCALAPPDATA%\Platform\dev-outbox\email\` (code lasts 5 minutes).
- **Idempotency:** every action carries a fresh `Idempotency-Key`; replay cases say so.
- **Hidden-name checks:** search the raw JSON text for the freelancer's `qa-p6m5` name and e-mail, not only the field that should hold it.
- **Decisions under test (2026-12-22):** batch approval per service (not all-or-nothing); extra rounds 1-5 at a time, audited; a hidden comment's stars still count in the average; a reassigned freelancer keeps read-only access to their own rounds; admin hold/cancel reasons are visible to a newly assigned freelancer; ratings admin-only, never shown to the freelancer.
- **Assumptions:** A-B3-1 the question origin (IN_PROGRESS or DELIVERED) decides where the reply returns; the run records the real answer. A-B3-2 there is no separate "site hand-over" endpoint: it is the delivery and acceptance of an implementation service (B3-API-29..31). Where a case says "record", the contract does not fix the detail and the Tech Lead decides if it is a bug.

## P6M2-8: audit evidence check (cases B3-API-54, 109, 111)

Run after the grant (B3-API-52) and after the hide (B3-API-108). Use the dev database with the pgpass entry of the Windows user (no password on the command line):

```
psql -h localhost -U claudelocal_admin -d dsr_dev -c "select action, entity_id, actor_user_id, created_at from audit_log where action in ('EXTRA_REVISIONS_GRANTED','RATING_COMMENT_HIDDEN') order by created_at desc limit 10;"
```

Expected: one `EXTRA_REVISIONS_GRANTED` row for the service of B3-API-52 and one `RATING_COMMENT_HIDDEN` row for the rating of B3-API-108, and still one after the refused second hide (B3-API-111). If a column name differs, first run `\d audit_log` and adapt; record the real names in the results. Also count rows per action before and after, so earlier rows do not confuse the result. Never insert, update or delete audit rows (append-only). If the table or action names differ (`audit_events`), use `\dt *audit*`.

## Clean-up

Dev: users, projects, services, files and history rows with `qa-p6m5` stay as evidence until the end of M5, then t-clean removes the users and projects they own (audit rows stay, append-only; local upload files removed). Staging: records stay and are listed for go-live clean-up with `qa-p5m*`, `qa-p3m*`, `qa-smoke-*`. Never delete audit or history rows by SQL.
