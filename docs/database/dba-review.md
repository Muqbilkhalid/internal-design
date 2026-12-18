# DBA review of the database design (Phase 1)

| Item | Value |
|---|---|
| Reviewed | `docs/database/erd.md` v0.9 (2026-12-17); resolutions applied in **v1.1** (all 21 findings Resolved or Accepted, §7) |
| Against | `docs/architecture/erd-review.md` (Tech Lead, ER-1..ER-17), `docs/architecture/architecture.md` v1.0 §2, §4, §7, §8, §10.1, `docs/analysis/srs-v0.2.md` §8 (NFR-06/07/08/13/14/21), §9 (AUD-01..08), §10, client answers in `open-questions.md` (OQ-6: Saudi cloud region, data kept **5 years**, year 1 = 5,000 clients, 200 freelancers, 1,000 projects/month) |
| Reviewer | DBA |
| Date | 2026-12-17 |
| Target | PostgreSQL 17 (managed, KSA region), EF Core 10 + Npgsql |
| Verdict | **Approved with changes.** No Blocking finding. The **6 Major findings (DBA-1..DBA-6) must be resolved in the ERD before the first migration is written** (M4 t2). Minor findings should be resolved in the same pass or accepted with a reason. |

Scope: design review only. I did not edit `erd.md`; the backend developer applies the fixes and fills in the
"Resolution" column in §7. I have no access to any database; all SQL below is a proposal for the migrations.

Overall, this is a strong design: snake_case naming, `timestamptz` in UTC, `numeric(14,2)` for SAR, CHECK-based enums,
partial unique indexes for the business rules (BR-05/06, one open info request, one draft round, one rating), DB-enforced
append-only history, and an anonymization model that keeps personal data in a few columns. The findings are mostly
about what happens in year 2 to year 5: purging, FK indexes for deletes, and operating roles.

---


## Contents

This document is split into parts. Read only the part you need, and edit the part, not this page.

| Part | Lines | Covers |
|---|---|---|
| [01-1-findings.md](dba-review/01-1-findings.md) | 359 | 1. Findings (DBA-1 · Major · Retention: the 5-year purge is impossible with the current triggers and FKs, DBA-2 · Major · Object ownership and default privileges do not work as written, DBA-3 · Major · FK columns without an index on tables that are deleted from, DBA-4 · Major · Outbox: messages in PROCESSING are never picked up again after a worker crash, DBA-5 · Major · Arabic search: database locale and Arabic normalization, DBA-6 · Major · Denormalized `project_id` / `project_service_id` copies are not checked …) |
| [02-2-volumes-and-growth-nfr-07.md](dba-review/02-2-volumes-and-growth-nfr-07.md) | 240 | 2. Volumes and growth (NFR-07); 3. Retention plan (answer to ERD P-8); 4. KSA data residency checklist (NFR-14, architecture §8); 5. Backup, PITR and restore tests (NFR-08); 6. Managed PostgreSQL requirements for the cloud choice (answer to ERD P-12, input to Q-1); 7. Summary of findings; 8. Open questions and assumptions (3.1 Rules, 3.2 Project purge procedure (outline for the build phase), 5.1 Approach, 5.2 RPO / RTO proposal, 5.3 Monthly restore test (procedure)) |
