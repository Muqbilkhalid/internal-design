# Database design (ERD): Interior Design & Fit-out Platform, Phase 1

| Item | Value |
|---|---|
| Version | **1.1** (DBA findings DBA-1..DBA-21 and Tech Lead ER-1..ER-17 applied) |
| Date | 2026-12-17 |
| Reviews | `docs/architecture/erd-review.md` (Tech Lead), `docs/database/dba-review.md` (DBA, resolutions in its §7) |
| Author | Backend Developer (for tech-lead-architect) |
| Target | PostgreSQL 17, EF Core 10 + Npgsql, ASP.NET Core Identity |
| Requirements baseline | `docs/analysis/srs-v0.2.md` + `open-questions.md` "Client answers" (all suggested answers accepted, **OQ-5: ratings visible to admins only**). `srs-v1.0.md` does not exist yet: re-check this document when it is issued |
| Architecture | `docs/architecture/architecture.md` v1.0 (§2 auth, §3 authorization, §4 workflow, §5 files, §7 outbox, §10.1 append-only, §11 API) |
| Status | Design only. No migrations or production code in this phase |

Because the client accepted the suggested answers, the SRS **[ASSUMPTION]** labels behind OQ-1..OQ-11 are treated
as confirmed. Design choices made by the backend developer that the Tech Lead or DBA should confirm are marked
**[TL?]** and are listed in §6.


## Contents

This document is split into parts. Read only the part you need, and edit the part, not this page.

| Part | Lines | Covers |
|---|---|---|
| [01-change-log.md](erd/01-change-log.md) | 222 | Change log; 0. Conventions; 1. ER diagrams (v1.1 (2026-12-17): DBA review and Tech Lead ERD review applied, v0.9 (2026-12-17), 0.1 Module ownership (architecture §1.2), 1.1 Identity, roles, organizations (reserved) and freelancers) |
| [02-1-2-catalog-projects-services-workflow-a.md](erd/02-1-2-catalog-projects-services-workflow-a.md) | 278 | 1.2 Catalog, projects, services, workflow and assignments, 1.3 Deliverables, files, chat and ratings |
| [03-1-4-notifications-outbox-and-audit.md](erd/03-1-4-notifications-outbox-and-audit.md) | 87 | 2. Table-by-table specification (1.4 Notifications, outbox and audit) |
| [04-2-1-identity.md](erd/04-2-1-identity.md) | 258 | 2.1 Identity |
| [05-2-2-users-freelancers.md](erd/05-2-2-users-freelancers.md) | 276 | 2.2 Users (freelancers), 2.3 Catalog and lookups, 2.4 Projects |
| [06-2-5-workflow.md](erd/06-2-5-workflow.md) | 279 | 2.5 Workflow, 2.6 Assignments, 2.7 Deliverables, 2.8 Files, 2.9 Chat |
| [07-2-10-ratings.md](erd/07-2-10-ratings.md) | 187 | 2.10 Ratings, 2.11 Notifications and outbox, 2.12 Audit, 2.13 Retention configuration |
| [08-3-cross-cutting-design.md](erd/08-3-cross-cutting-design.md) | ~310 | 3.1 Roles, grants, append-only and immutability triggers (AUD-04, NFR-21, DBA-1, DBA-2, DBA-16, DBA-17), 3.2 Concurrency (NFR-18), 3.3 Reference numbers (FR-25), 3.4 Anonymization (FR-10, NFR-13 PDPL), 3.5 EF Core mapping notes; 4. Seed data |
| [09-5-coverage-matrix.md](erd/09-5-coverage-matrix.md) | ~165 | 5. Coverage matrix (5.1 Functional requirements, 5.2 Business rules, 5.3 Audit requirements); 6. Open points for the Tech Lead / DBA (6.0 status of open items) |
| [10-3-6-retention-outbox-search-composite-fks.md](erd/10-3-6-retention-outbox-search-composite-fks.md) | ~125 | 3.6 Retention and purge (purge procedure, delete order), 3.7 Outbox / dispatch lease, 3.8 Arabic search (locale, `normalize_search`, generated columns), 3.9 Composite FKs for denormalized copies |
