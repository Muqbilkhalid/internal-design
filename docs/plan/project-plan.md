# Project plan: Interior Design & Fit-out Platform

Version 0.1 · 2026-12-17 · PM / Product Owner

## Goal
Build a platform for the interior design and fit-out industry in KSA. In the long run it connects every stakeholder
across the project lifecycle. The **first release** connects clients with freelance designers and implementers:
a client creates a project and requests services, an admin assigns them, and the work is tracked to completion.

## Scope summary (first release)
- **Roles:** client (web + mobile), freelancer as Designer and/or Implementer (web), platform admin (web).
- **Features:**
  - Projects with several services and a catalog of 16 services.
  - Admin assignment with freelancer accept/decline.
  - Auto hand-over from design to implementation.
  - Revisions (max 3), chat, files and links, ratings, notifications.
  - Arabic and English, KSA, SAR.
- **Not in the first release:** payments, quotations, organizations, marketplace.
- **Details:** `docs/plan/phase-1-scope-draft.md`, `docs/analysis/srs-v0.2.md`.

## Phases and milestones
| Phase | Status | Milestones (owner) |
|---|---|---|
| P1 – Analysis & design | **Proposed, waiting for client approval** | M1 SRS v1.0 + models (System Analyst) · M2 Architecture (Tech Lead) · M3 ERD (Backend) · M4 DBA review (DBA) · M5 UX/UI (UI/UX Designer) |
| P2 – Build: backend + web | To be proposed after P1 | Defined from the Tech Lead's build plan (M2) |
| P3 – Build: client mobile app | To be proposed after P1 | — |
| P4 – Testing & release | To be proposed | QA sign-off, staging, production (the client does the store uploads and production steps) |

## Team
PM / Product Owner, System Analyst, Tech Lead / Architect, Backend Developer, DBA, UI/UX Designer, Frontend Web
Developer, Mobile Developer, QA Tester, DevOps Engineer.

## Assumptions
- The client answers questions within 2 working days.
- Payments stay outside the platform in the first release.
- Durations below are **estimates** and will be re-planned after P1 (M2 build plan).

## Timeline (estimate)
```mermaid
gantt
    title First release — estimated timeline
    dateFormat YYYY-MM-DD
    excludes weekends
    section P1 Analysis & design
    P1 approval by client          :milestone, a0, 2026-12-20, 0d
    M1 SRS v1.0 + models           :m1, 2026-12-20, 5d
    M2 Architecture & standards    :m2, after m1, 5d
    M3 ERD                         :m3, after m1, 4d
    M4 DBA review                  :m4, after m3, 2d
    M5 UX/UI design                :m5, after m1, 10d
    P1 sign-off                    :milestone, a1, after m5, 0d
    section P2 Build backend + web
    Backend + web app              :p2, after a1, 30d
    section P3 Client mobile app
    Flutter client app             :p3, after a1, 25d
    section P4 Testing & release
    QA, staging, release           :p4, after p2, 10d
```
