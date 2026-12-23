# Solution architecture: Interior Design & Fit-out Platform, Phase 1

| Item | Value |
|---|---|
| Version | 1.0 (Phase 1 design baseline) |
| Date | 2026-12-17 |
| Author | Tech Lead / Architect |
| Requirements baseline | `docs/analysis/srs-v0.2.md` + client answers OQ-1..OQ-11 in `docs/analysis/open-questions.md` (OQ-5: ratings visible to **admins only**). Re-check against `srs-v1.0.md` when it is issued |
| Related | [`tech-stack.md`](tech-stack.md), [`coding-standards.md`](coding-standards.md), [`git.md`](git.md), [`risks.md`](risks.md), [`build-plan.md`](build-plan.md), [`../database/erd.md`](../database/erd.md) |

Items marked **[DECISION NEEDED]** need the client (see §12). Everything else is a Tech Lead decision.

---


## Contents

This document is split into parts. Read only the part you need, and edit the part, not this page.

| Part | Lines | Covers |
|---|---|---|
| [01-1-overview.md](architecture/01-1-overview.md) | 296 | 1. Overview; 2. Authentication (FR-01..FR-09, NFR-03, NFR-04, NFR-16); 3. Authorization (NFR-02, §2.3, DA-01..DA-04, BR-17, BR-18); 4. Workflow enforcement (§4, BR-13, NFR-12, NFR-18, AUD-01..AUD-03); 5. Files (FR-22g, FR-42, FR-47, FR-54, NFR-05, NFR-14); 6. Chat and real time (FR-53..FR-56, NFR-06); 7. Notifications (§7, FR-57..FR-60, NFR-17); 8. Hosting and data residency (NFR-08, NFR-14, OQ-6); 9. Localization (FR-69..FR-71, NFR-10); 10. Cross-cutting (1.1 Components, 1.2 Backend module boundaries (modular monolith), 4.1 One table-driven state machine, 4.2 Project status, 4.3 Hand-over (§4.3, BR-10, BR-11), 10.1 Append-only history (AUD-04, NFR-21)) |
| [03-11-5-contract-additions.md](architecture/03-11-5-contract-additions.md) | 150 | 11.5 Contract additions v1.1 (G1–G14: service list, chat inbox, resend/2FA send, audit feed, client detail, invitations, search, re-auth, unread count, dashboard DTOs, allowedActions rate/grant, request bodies, Idempotency-Key); 11.6 Settled mismatches (DRAFT history row, FR-27 add-service flow) |
| [02-11-api-contract-v1.md](architecture/02-11-api-contract-v1.md) | 200 | 11. API contract (v1); 12. NFR traceability; 13. Decisions that need the client (11.1 Endpoints, 11.2 Service actions → transitions, 11.3 Main DTOs (shape), 11.4 Error format (RFC 9457)) |
