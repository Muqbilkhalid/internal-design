# Project service lifecycle: state diagram

Version 1.0 · 2026-12-18 · System Analyst

## Change log
| Version | Date | Change |
|---|---|---|
| 1.0 | 2026-12-18 | Matches SRS v1.0 §4 and ERD v1.1. Added the service status **DRAFT** (no history row); T-01 / T-02 now start from DRAFT. T-12 returns to `awaiting_return_status` and T-18 to `resume_status`, with the AWAITING_CLIENT → ON_HOLD → AWAITING_CLIENT case. ASSUMPTION labels removed. T-11 / T-12 are a question and reply on the service page, not chat. The client sees "Waiting for confirmation" (no name) in PENDING_ACCEPTANCE. Affects: backend (transition table), web / mobile, tests. |
| 0.2 | 2026-12-17 | Replaces `request-state-draft.md` v0.1. The lifecycle is now per **project service** (not per request). New states: WAITING_FOR_DESIGN, PENDING_ACCEPTANCE, PENDING_CLIENT_APPROVAL. Added auto hand-over and double acceptance. Removed DRAFT (now at project level), REJECTED and auto-accept. Affects: backend (transition table), web / mobile (status labels and actions), tests. |

All states and transitions are confirmed. Transition ids match SRS v1.0 §4.2 and `service_status_history.transition_code`.

```mermaid
stateDiagram-v2
    direction TB
    [*] --> DRAFT : Client saves project or adds a service (no history row)
    DRAFT --> SUBMITTED : T-01 Client submits project (no unfinished linked design)
    DRAFT --> WAITING_FOR_DESIGN : T-02 Client submits project (linked design not completed)

    WAITING_FOR_DESIGN --> PENDING_ACCEPTANCE : T-06 System - design COMPLETED and designer is Implementer (hand-over offer)
    WAITING_FOR_DESIGN --> SUBMITTED : T-07 System - design COMPLETED, designer not eligible
    WAITING_FOR_DESIGN --> SUBMITTED : T-22 Admin unlinks + reason

    SUBMITTED --> PENDING_ACCEPTANCE : T-03 Admin assigns eligible freelancer

    PENDING_ACCEPTANCE --> IN_PROGRESS : T-04 Freelancer accepts (normal offer)
    PENDING_ACCEPTANCE --> PENDING_CLIENT_APPROVAL : T-08 Freelancer accepts hand-over offer (1st acceptance)
    PENDING_ACCEPTANCE --> SUBMITTED : T-05 Freelancer declines + reason

    PENDING_CLIENT_APPROVAL --> IN_PROGRESS : T-09 Client approves implementer (2nd acceptance)
    PENDING_CLIENT_APPROVAL --> SUBMITTED : T-10 Client declines + reason

    IN_PROGRESS --> AWAITING_CLIENT : T-11 Freelancer asks a question on the service page (sets awaiting_return_status)
    REVISION --> AWAITING_CLIENT : T-11 Freelancer asks a question on the service page (sets awaiting_return_status)
    AWAITING_CLIENT --> IN_PROGRESS : T-12 Client replies on the service page (awaiting_return_status)
    AWAITING_CLIENT --> REVISION : T-12 Client replies on the service page (awaiting_return_status)

    IN_PROGRESS --> DELIVERED : T-13 Freelancer delivers files/links (impl - site hand-over)
    DELIVERED --> REVISION : T-14 Client requests changes (rounds left)
    REVISION --> DELIVERED : T-15 Freelancer re-delivers
    DELIVERED --> COMPLETED : T-16 Client accepts

    state "ON_HOLD" as ON_HOLD
    IN_PROGRESS --> ON_HOLD : T-17 Admin + reason
    AWAITING_CLIENT --> ON_HOLD : T-17
    DELIVERED --> ON_HOLD : T-17
    REVISION --> ON_HOLD : T-17
    ON_HOLD --> IN_PROGRESS : T-18 Admin resumes (to resume_status)

    COMPLETED --> [*]
    CANCELLED --> [*]

    note right of PENDING_ACCEPTANCE
        Reassign T-21 (Admin + reason) from PENDING_ACCEPTANCE,
        PENDING_CLIENT_APPROVAL, IN_PROGRESS, AWAITING_CLIENT,
        DELIVERED, REVISION, ON_HOLD gives PENDING_ACCEPTANCE (new freelancer).
    end note
    note left of CANCELLED
        T-19 Client + reason: SUBMITTED, WAITING_FOR_DESIGN,
        PENDING_ACCEPTANCE, PENDING_CLIENT_APPROVAL.
        T-20 Admin + reason: any non-final state (not DRAFT).
        The client cancels only before work starts (OQ-10).
    end note
```

T-18 returns to `resume_status`, the state the service was in before the hold (IN_PROGRESS, AWAITING_CLIENT, DELIVERED
or REVISION). Only one arrow is drawn to keep the diagram readable.

**Return pointers (backend only):** `resume_status` is set by T-17. `awaiting_return_status` (IN_PROGRESS or REVISION) is
set by T-11, kept while the service is ON_HOLD, and used by T-12. So AWAITING_CLIENT → ON_HOLD → resume → AWAITING_CLIENT →
reply returns to the original state. T-21 from AWAITING_CLIENT closes the open question and clears the pointer.

**What the client sees:** in PENDING_ACCEPTANCE (normal or hand-over offer, also after a reassignment) the client sees
"Waiting for confirmation" and no name (DA-05). The name appears at PENDING_CLIENT_APPROVAL and from IN_PROGRESS.

## Project status (derived)
```mermaid
stateDiagram-v2
    direction LR
    [*] --> DRAFT : Client saves
    DRAFT --> [*] : Client deletes draft
    DRAFT --> ACTIVE : Client submits (each service leaves DRAFT by T-01 / T-02)
    ACTIVE --> COMPLETED : All services final, at least one COMPLETED
    ACTIVE --> CANCELLED : All services CANCELLED
    COMPLETED --> [*]
    CANCELLED --> [*]
```

## Explanation
- **Each service has its own lifecycle.** A project with D-01 + I-01 has two lifecycles, and I-01 is linked to D-01.
- **Happy path (normal assignment):** Submitted → Pending acceptance → In progress → Delivered → Completed.
- **Linked implementation:** it waits in *Waiting for design* until the client accepts the final design (D-01 COMPLETED).
  Then either the **auto hand-over** happens (the designer also holds Implementer: offer → freelancer accepts → client
  approves → In progress), or the service goes to the admin queue.
- **A decline by anyone** (the freelancer on any offer, or the client on a hand-over implementer) sends the service back to
  *Submitted*, and the admin chooses.
- **DRAFT** exists only until the client submits. It is visible only to the client and writes no history row.
- **Revisions:** 3 rounds per service in total. When the limit is reached, T-14 is blocked until an admin grants more rounds.
  The grant is a logged action, not a state change.
- **Final:** Completed and Cancelled cannot be reopened.
- Every transition is checked by the backend (from-state + role + ownership) and writes one history record
  (who, when, from, to, reason).

**Covers:** FR-36..FR-52, FR-61; BR-09..BR-16, BR-19, BR-24, BR-25, BR-27, BR-28, BR-30; DA-05; AUD-01..AUD-03; SRS §4.
