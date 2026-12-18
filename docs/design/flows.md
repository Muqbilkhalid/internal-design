# User flows and information architecture (Phase 1)

Version 0.1 · 2026-12-17 · UI/UX Designer (for tech-lead-architect, milestone M5, task t1)

| Item | Value |
|---|---|
| Sources | `docs/analysis/srs-v0.2.md`, `open-questions.md` (session 5/6 answers), `models/use-cases.md`, `models/service-state.md`, `models/activity-project-lifecycle.md`, `docs/architecture/architecture.md` §2–§11 |
| Not used | `request-state-draft.md` (obsolete). `srs-v1.0.md` does not exist yet, so v0.2 + the OQ answers are the baseline |
| Covers | UC-01..UC-25 (see §5) |


## Contents

This document is split into parts. Read only the part you need, and edit the part, not this page.

| Part | Lines | Covers |
|---|---|---|
| [01-change-log.md](flows/01-change-log.md) | 167 | Change log; 1. Information architecture overview; 2. Sitemap and routes per role (Baseline that changes the analysis documents, Conventions used in this document, 2.1 Auth and public (`/auth/*`, `/legal/*`): web; the same screens are in the app, 2.2 Client web (`/client/*`), 2.3 Client Flutter app (clients only), 2.4 Freelancer web (`/freelancer/*`) …) |
| [02-3-flows.md](flows/02-3-flows.md) | 341 | 3. Flows (FL-01 Client sign-up (4 methods): UC-01, FL-02 Sign-in, all roles, including admin 2FA, invitations and password reset: UC-02, FL-03 Create and submit a project (wizard): UC-04, UC-05, FL-04 Edit project, add a service, cancel a service (client): UC-06, FL-05 Admin assign and reassign: UC-07, FL-06 Freelancer responds to an offer (normal or hand-over): UC-08 …) |
| [03-4-action-buttons-per-status-from-allowed.md](flows/03-4-action-buttons-per-status-from-allowed.md) | 69 | 4. Action buttons per status (from `allowedActions`); 5. Traceability: UC-01..UC-25 → flows and screens; 6. Design decisions and open questions for tech-lead-architect |
