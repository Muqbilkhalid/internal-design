# Software Requirements Specification: Interior Design & Fit-out Platform, Phase 1

| Item | Value |
|---|---|
| Version | **1.0** (requirements baseline for Phase 1, the first release) |
| Date | 2026-12-18 |
| Author | System Analyst (for pm-product-owner) |
| Status | Issued for client agreement. No blocking assumption is left. Open items are in §12 "Pending client decisions", each with a recommended answer |
| Supersedes | `srs-v0.2.md` (superseded) and `requirements-draft.md` v0.1 |

## Change log
| Version | Date | Change |
|---|---|---|
| 1.0 | 2026-12-18 | Applies the client's answers OQ-1..OQ-11 (ratings admin-only; no acceptance on the client's behalf; own design files; 3 revisions in total; contact only through the chat; Saudi region; cancel only before work starts; Arabic by the team, approved by the client). **Removed N-20.** The offered freelancer's name is hidden from the client until they accept (DA-05, BR-28). Added the service status **DRAFT** and the **`awaiting_return_status`** (with `resume_status`) pointers; T-01/T-02 start from DRAFT. Questions and replies are on the service page, not in the chat (FR-41). Retention periods are configuration (NFR-22). Removed the answered **[ASSUMPTION]** labels. Added §12 Pending client decisions. Freelancer dashboards and notifications no longer show ratings |
| 0.2 | 2026-12-17 | Full rewrite for the KSA interior design and fit-out platform |
| 0.1 | 2026-12-17 | Internal design-request tool (superseded) |

> **How to read this document**
> - There are no [ASSUMPTION] labels any more. Everything in the text is confirmed by the client, or is a default of the
>   design that the client approved with the architecture and ERD (M2, M3), or is listed in §12 with a recommendation.
> - Ids are stable from v0.2 (FR, BR, NFR, AUD, DA, T, N). New ids: DA-05, DA-06, BR-28..BR-30, NFR-22. Retired: N-20.
> - Sources: [`client-brief.md`](client-brief.md), [`open-questions.md`](open-questions.md), [`../database/erd.md`](../database/erd.md),
>   [`../architecture/architecture.md`](../architecture/architecture.md) §13, [`../design/handoff.md`](../design/handoff.md).

## Contents

Read only the part you need, and edit the part, not this page.

| Part | Covers |
|---|---|
| [01-introduction-and-roles.md](srs-v1.0/01-introduction-and-roles.md) | 1. Introduction, scope; 2. Users, roles, permissions matrix, data access rules DA-01..DA-06 |
| [02-functional-requirements.md](srs-v1.0/02-functional-requirements.md) | 3. Functional requirements FR-01..FR-71 |
| [03-workflow-and-business-rules.md](srs-v1.0/03-workflow-and-business-rules.md) | 4. Service workflow (statuses, T-01..T-22, project status); 5. Business rules BR-01..BR-30 |
| [04-catalog-notifications-nfr.md](srs-v1.0/04-catalog-notifications-nfr.md) | 6. Service catalog; 7. Notification events; 8. Non-functional requirements NFR-01..NFR-22 |
| [05-audit-data-glossary-pending.md](srs-v1.0/05-audit-data-glossary-pending.md) | 9. Audit; 10. Data constraints; 11. Glossary; **12. Pending client decisions**; 13. Related documents |
