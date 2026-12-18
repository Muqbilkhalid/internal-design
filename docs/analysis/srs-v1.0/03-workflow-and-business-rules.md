<!-- Part 3 of 5 of srs-v1.0.md (analysis/srs-v1.0.md). Contents: ../srs-v1.0.md -->
## 4. Service workflow (state machine)

Each **project service** has its own lifecycle. The diagram is in [`models/service-state.md`](../models/service-state.md).
All states, transitions and rules in this section are confirmed. The status names are the codes used in the database
(ERD v1.1, `project_services.status`).

### 4.1 Statuses
| Code | Name (EN) | Meaning | Final? |
|---|---|---|---|
| DRAFT | Draft | The service belongs to a project that is not submitted yet (or was just added by the client). Only the client sees it. **No status-history row is written** for DRAFT. It is not assigned and not visible to freelancers or admins | No |
| WAITING_FOR_DESIGN | Waiting for design | Implementation waits until its linked design service is COMPLETED | No |
| SUBMITTED | Submitted | Waiting for an admin to assign a freelancer | No |
| PENDING_ACCEPTANCE | Pending acceptance | Offered to a freelancer (by the admin, or automatically as a hand-over offer), waiting for accept / decline. The client sees "Waiting for confirmation" without the name (DA-05) | No |
| PENDING_CLIENT_APPROVAL | Pending client approval | Hand-over only: the freelancer accepted, and the client must approve them as implementer | No |
| IN_PROGRESS | In progress | Freelancer is working | No |
| AWAITING_CLIENT | Awaiting client | Freelancer asked the client for information on the service page | No |
| DELIVERED | Delivered | Delivery (design files / site hand-over) is waiting for the client's review | No |
| REVISION | Revision | Client asked for changes. Freelancer is reworking | No |
| ON_HOLD | On hold | Paused by an admin | No |
| COMPLETED | Completed | Client accepted the delivery | **Yes** |
| CANCELLED | Cancelled | Withdrawn by the client or an admin | **Yes** |

**Return pointers** (written only by the backend, never by a client app):
- `resume_status`: the state ON_HOLD came from. T-18 returns to it.
- `awaiting_return_status` (IN_PROGRESS or REVISION): the state AWAITING_CLIENT returns to (T-12). It is kept while the service is ON_HOLD, because a service can go AWAITING_CLIENT → ON_HOLD → AWAITING_CLIENT → back to the original state.

The project itself has the statuses DRAFT, ACTIVE, COMPLETED and CANCELLED (§4.4).

### 4.2 Transition table
"Freelancer" = the freelancer currently assigned or offered. Every transition from T-01 on writes a status-history
record (AUD-01). The API rejects any transition that is not listed here, and any transition made by a role that is not
listed. Reason text, where required, is 10–1,000 characters.

| # | From | To | Trigger | Allowed role | Reason required |
|---|---|---|---|---|---|
| T-01 | DRAFT | SUBMITTED | Client submits the project (or adds a service to an ACTIVE project). The service has no unfinished linked design | Client (owner) | No |
| T-02 | DRAFT | WAITING_FOR_DESIGN | Client submits. The service is linked to a design service that is not COMPLETED | Client (owner) | No |
| T-03 | SUBMITTED | PENDING_ACCEPTANCE | Assign an eligible freelancer | Admin | No |
| T-04 | PENDING_ACCEPTANCE | IN_PROGRESS | Freelancer accepts a normal assignment | Freelancer | No |
| T-05 | PENDING_ACCEPTANCE | SUBMITTED | Freelancer declines (normal assignment **or** hand-over offer). Goes back to the admin | Freelancer | **Yes** |
| T-06 | WAITING_FOR_DESIGN | PENDING_ACCEPTANCE | **Auto hand-over**: the linked design becomes COMPLETED and the designer is eligible as implementer (BR-10). Offer is flagged "hand-over" | System | No |
| T-07 | WAITING_FOR_DESIGN | SUBMITTED | Linked design becomes COMPLETED and the designer is not eligible as implementer | System | No |
| T-08 | PENDING_ACCEPTANCE (hand-over) | PENDING_CLIENT_APPROVAL | Freelancer accepts the hand-over offer (**1st acceptance**) | Freelancer | No |
| T-09 | PENDING_CLIENT_APPROVAL | IN_PROGRESS | Client approves the freelancer as implementer (**2nd acceptance**) | Client (owner) | No |
| T-10 | PENDING_CLIENT_APPROVAL | SUBMITTED | Client declines the implementer. The admin chooses | Client (owner) | **Yes** |
| T-11 | IN_PROGRESS, REVISION | AWAITING_CLIENT | Ask the client for information (a question on the service page). Sets `awaiting_return_status` to the state it came from | Freelancer | **Yes** (the question) |
| T-12 | AWAITING_CLIENT | `awaiting_return_status` (IN_PROGRESS / REVISION) | Client replies on the service page | Client (owner) | No (reply text required) |
| T-13 | IN_PROGRESS | DELIVERED | Deliver (≥1 file or link). For implementation, this is the site hand-over | Freelancer | No |
| T-14 | DELIVERED | REVISION | Request changes. Allowed only while rounds used < rounds allowed (BR-12) | Client (owner) | **Yes** (change comments) |
| T-15 | REVISION | DELIVERED | Re-deliver (≥1 new file or link) | Freelancer | No |
| T-16 | DELIVERED | COMPLETED | Accept the delivery (design: accept the final design; implementation: accept the site hand-over). Triggers T-06/T-07 on linked services and the rating request | Client (owner) | No |
| T-17 | IN_PROGRESS, AWAITING_CLIENT, DELIVERED, REVISION | ON_HOLD | Put on hold. Sets `resume_status` | Admin | **Yes** |
| T-18 | ON_HOLD | `resume_status` | Resume | Admin | No |
| T-19 | SUBMITTED, WAITING_FOR_DESIGN, PENDING_ACCEPTANCE, PENDING_CLIENT_APPROVAL | CANCELLED | Client cancels **before work starts** (OQ-10) | Client (owner) | **Yes** |
| T-20 | any non-final state (not DRAFT) | CANCELLED | Admin cancels at any time | Admin | **Yes** |
| T-21 | PENDING_ACCEPTANCE, PENDING_CLIENT_APPROVAL, IN_PROGRESS, AWAITING_CLIENT, DELIVERED, REVISION, ON_HOLD | PENDING_ACCEPTANCE | **Reassign** to another eligible freelancer (normal offer, not hand-over). Writes an assignment record. From AWAITING_CLIENT the open question is closed and `awaiting_return_status` is cleared | Admin | **Yes** |
| T-22 | WAITING_FOR_DESIGN | SUBMITTED | Unlink from the design (e.g. the linked design was cancelled, BR-19) | Admin | **Yes** |

**Not state changes (logged actions):** the admin grants extra revision rounds (FR-46, AUD-07). A client deletes a
DRAFT project (no transition, no history).

### 4.3 Hand-over and double acceptance: summary
1. Client accepts the final design (T-16) → design service COMPLETED.
2. For each linked implementation service in WAITING_FOR_DESIGN:
   - the designer holds Implementer (and is eligible) → T-06 hand-over offer → freelancer accepts (T-08) → client approves (T-09) → IN_PROGRESS;
   - the freelancer declines (T-05) or the client declines (T-10) → SUBMITTED → the admin assigns (T-03) as usual;
   - the designer is not eligible → T-07 → SUBMITTED → the admin assigns.
3. A normal admin assignment of an implementation service does **not** need the client's approval.
4. If the actor cancels a design service that has waiting implementation services, they choose what happens to those
   services (BR-19, OQ-7).

### 4.4 Project status (derived)
| Status | Rule |
|---|---|
| DRAFT | Saved, not submitted (all services DRAFT). Only the client sees it. Can be deleted |
| ACTIVE | Submitted, and at least one service is not final |
| COMPLETED | All services are final and at least one is COMPLETED |
| CANCELLED | All services are CANCELLED |

The project status is calculated by the backend after every service transition and is not set by users directly.
The project's `closed_at` date, set when it becomes COMPLETED or CANCELLED, starts the retention period (NFR-22).
Adding a service to a COMPLETED or CANCELLED project is not allowed: the client starts a new project.

---

## 5. Business rules

| ID | Rule |
|---|---|
| BR-01 | A client account is only a client. A freelancer cannot be a client: the same email or mobile number cannot be used for a client account and a freelancer / admin account. |
| BR-02 | In Phase 1, freelancers are created only by admins. There is no freelancer self-registration. |
| BR-03 | A freelancer has at least one work role (Designer, Implementer) and may have both. |
| BR-04 | **Eligibility:** a service can be offered only to a freelancer who is active, holds the work role that matches the service type, and is enabled for that catalog service. A city outside the freelancer's coverage gives a warning, not a block. |
| BR-05 | A project has at least one service. The same catalog service cannot appear twice in one project. |
| BR-06 | A service has at most one current freelancer at a time. |
| BR-07 | Only active catalog services can be requested. Stopping a service does not affect services already requested. |
| BR-08 | An implementation service whose "needs a design" is **Yes** must be linked to a design service of the same project, or must include the client's own existing design files (OQ-2). |
| BR-09 | A linked implementation service cannot be assigned or started until its design service is COMPLETED, which means the client accepted the final design. |
| BR-10 | **Auto hand-over:** when a design service becomes COMPLETED and its designer holds the Implementer role (and is active and enabled for the implementation service), each linked implementation service waiting for that design is offered automatically to the same freelancer. |
| BR-11 | **Double acceptance:** for a hand-over offer, the freelancer accepts first and the client approves second. If either declines, the service returns to the admin (SUBMITTED), who chooses the implementer. |
| BR-12 | A service allows at most **3 revision rounds in total** over its whole life. The admin may grant more, with a reason. A round is counted each time the client requests changes (T-14) (OQ-3). |
| BR-13 | Only the transitions in §4.2 are allowed, and only by the listed roles. The backend validates both the from-state and the actor. |
| BR-14 | A reason is mandatory where §4.2 says so. It is 10–1,000 characters and is stored in the history. |
| BR-15 | COMPLETED and CANCELLED are final and cannot be reopened. Further work is a new service or project. |
| BR-16 | Delivering (T-13, T-15) requires at least one new deliverable (file or link) in that round. |
| BR-17 | Ownership: a client acts only on their own projects. A freelancer acts only on services currently offered or assigned to them. |
| BR-18 | Reassignment needs a reason. The previous freelancer loses write access at once. |
| BR-19 | Cancelling a design service that has linked implementation services in WAITING_FOR_DESIGN requires the **person cancelling to choose**: cancel those services too, or (admin only) unlink them (T-22) and send them to the admin queue (OQ-7). |
| BR-20 | Only the client of a COMPLETED service can rate its freelancer, once per service. |
| BR-21 | Budget and expected completion date are information only in Phase 1. There are no quotations, contracts or payments on the platform. |
| BR-22 | A freelancer with active assignments cannot be deactivated until those services are reassigned or cancelled. |
| BR-23 | Mobile OTP is accepted only for Saudi mobile numbers (+9665…) in Phase 1. |
| BR-24 | Project status is derived from its services (§4.4). |
| BR-25 | The client must accept the final design before any linked implementation can start. **Nobody accepts, approves or declines on the client's behalf**, admins included. If the client does not respond, the system sends reminders (after 3 days, N-21); the admin can put the service on hold or cancel it (OQ-1). There is no auto-accept. |
| BR-26 | All admins have the same permissions. There is no super-admin. |
| BR-27 | On reassignment, deliverables, the revision counter and the history stay with the service. The new freelancer sees the previous deliverables. |
| BR-28 | **Anonymity before acceptance:** the client never sees the name of a freelancer who is only offered a service (DA-05). Declined offers are never shown to the client. |
| BR-29 | **Contact privacy:** no direct contact details are shown between client and freelancer. All contact is through the chat, and questions to the client go through the service page (OQ-4, FR-41). |
| BR-30 | **Offers do not expire.** A reminder goes after 48 hours; the admin reassigns manually (OQ-8). |
