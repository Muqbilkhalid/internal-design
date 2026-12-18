<!-- Part 2 of 2 of srs-v0.2.md (analysis/srs-v0.2.md). Contents: ../srs-v0.2.md -->
## 4. Service workflow (state machine)

Each **project service** has its own lifecycle. The diagram is in [`models/service-state.md`](../models/service-state.md).
The states and the rules are confirmed (scope draft §6 and session 4). **[ASSUMPTION]** applies to: the name
PENDING_CLIENT_APPROVAL, the extra cancel / hold / reassign paths beyond the scope draft, and the "return to previous
state" behaviour.

### 4.1 Statuses
| Code | Name (EN) | Meaning | Final? |
|---|---|---|---|
| WAITING_FOR_DESIGN | Waiting for design | Implementation waits until its linked design service is COMPLETED | No |
| SUBMITTED | Submitted | Waiting for an admin to assign a freelancer | No |
| PENDING_ACCEPTANCE | Pending acceptance | Offered to a freelancer (by the admin, or automatically as a hand-over offer), waiting for accept / decline | No |
| PENDING_CLIENT_APPROVAL **[ASSUMPTION: name]** | Pending client approval | Hand-over only: the freelancer accepted, and the client must approve them as implementer | No |
| IN_PROGRESS | In progress | Freelancer is working | No |
| AWAITING_CLIENT | Awaiting client | Freelancer asked the client for information | No |
| DELIVERED | Delivered | Delivery (design files / site hand-over) is waiting for the client's review | No |
| REVISION | Revision | Client asked for changes. Freelancer is reworking | No |
| ON_HOLD | On hold | Paused by an admin | No |
| COMPLETED | Completed | Client accepted the delivery | **Yes** |
| CANCELLED | Cancelled | Withdrawn by the client or an admin | **Yes** |

The project itself has the statuses DRAFT, ACTIVE, COMPLETED and CANCELLED (§4.4).

### 4.2 Transition table
"Freelancer" = the freelancer currently assigned or offered. Every transition writes a status-history record (AUD-01).
The API rejects any transition that is not listed here, and any transition made by a role that is not listed.

| # | From | To | Trigger | Allowed role | Reason required |
|---|---|---|---|---|---|
| T-01 | (new) | SUBMITTED | Client submits the project. The service has no unfinished linked design | Client (owner) | No |
| T-02 | (new) | WAITING_FOR_DESIGN | Client submits the project. The service is linked to a design service that is not COMPLETED | Client (owner) | No |
| T-03 | SUBMITTED | PENDING_ACCEPTANCE | Assign an eligible freelancer | Admin | No |
| T-04 | PENDING_ACCEPTANCE | IN_PROGRESS | Freelancer accepts a normal assignment | Freelancer | No |
| T-05 | PENDING_ACCEPTANCE | SUBMITTED | Freelancer declines (normal assignment **or** hand-over offer). Goes back to the admin | Freelancer | **Yes** |
| T-06 | WAITING_FOR_DESIGN | PENDING_ACCEPTANCE | **Auto hand-over**: the linked design becomes COMPLETED and the designer is eligible as implementer (BR-10). Offer is flagged "hand-over" | System | No |
| T-07 | WAITING_FOR_DESIGN | SUBMITTED | Linked design becomes COMPLETED and the designer is not eligible as implementer | System | No |
| T-08 | PENDING_ACCEPTANCE (hand-over) | PENDING_CLIENT_APPROVAL | Freelancer accepts the hand-over offer (**1st acceptance**) | Freelancer | No |
| T-09 | PENDING_CLIENT_APPROVAL | IN_PROGRESS | Client approves the freelancer as implementer (**2nd acceptance**) | Client (owner) | No |
| T-10 | PENDING_CLIENT_APPROVAL | SUBMITTED | Client declines the implementer. The admin chooses | Client (owner) | **Yes** [ASSUMPTION] |
| T-11 | IN_PROGRESS, REVISION | AWAITING_CLIENT | Ask the client for information | Freelancer | **Yes** (the question) |
| T-12 | AWAITING_CLIENT | state it came from (IN_PROGRESS / REVISION) | Client replies | Client (owner) | No (reply text required) |
| T-13 | IN_PROGRESS | DELIVERED | Deliver (≥1 file or link). For implementation, this is the site hand-over | Freelancer | No |
| T-14 | DELIVERED | REVISION | Request changes. Allowed only while rounds used < rounds allowed (BR-12) | Client (owner) | **Yes** (change comments) |
| T-15 | REVISION | DELIVERED | Re-deliver (≥1 new file or link) | Freelancer | No |
| T-16 | DELIVERED | COMPLETED | Accept the delivery (for design: accept the final design; for implementation: accept the site hand-over). Triggers T-06/T-07 on linked services and the rating request | Client (owner) | No |
| T-17 | IN_PROGRESS, AWAITING_CLIENT, DELIVERED, REVISION | ON_HOLD | Put on hold | Admin | **Yes** |
| T-18 | ON_HOLD | state it came from | Resume | Admin | No |
| T-19 | SUBMITTED, WAITING_FOR_DESIGN, PENDING_ACCEPTANCE, PENDING_CLIENT_APPROVAL | CANCELLED | Client cancels before the work starts | Client (owner) | **Yes** |
| T-20 | any non-final state | CANCELLED | Admin cancels | Admin | **Yes** |
| T-21 | PENDING_ACCEPTANCE, PENDING_CLIENT_APPROVAL, IN_PROGRESS, AWAITING_CLIENT, DELIVERED, REVISION, ON_HOLD | PENDING_ACCEPTANCE | **Reassign** to another eligible freelancer (normal offer, not hand-over). Writes an assignment record | Admin | **Yes** |
| T-22 | WAITING_FOR_DESIGN | SUBMITTED | Unlink from the design (e.g. the linked design was cancelled, see BR-19) **[ASSUMPTION]** | Admin | **Yes** |

The scope draft lists cancel only from SUBMITTED, and on hold only from IN_PROGRESS. The extra cancel paths in T-19
and T-20 and the extra hold paths in T-17 come from the confirmed rule "the admin can reassign or cancel at any
non-final step". The client's cancel rights in T-19 are **[ASSUMPTION]**.

**Not a state change (logged action):** the admin grants extra revision rounds (FR-46, AUD-07).

### 4.3 Hand-over and double acceptance: summary
1. Client accepts the final design (T-16) → design service COMPLETED.
2. For each linked implementation service in WAITING_FOR_DESIGN:
   - the designer holds Implementer (and is eligible) → T-06 hand-over offer → freelancer accepts (T-08) → client approves (T-09) → IN_PROGRESS;
   - the freelancer declines (T-05) or the client declines (T-10) → SUBMITTED → the admin assigns (T-03) as usual;
   - the designer is not eligible → T-07 → SUBMITTED → the admin assigns.
3. A normal admin assignment of an implementation service does **not** need the client's approval **[ASSUMPTION]**.

### 4.4 Project status (derived) [ASSUMPTION]
| Status | Rule |
|---|---|
| DRAFT | Saved, not submitted. Only the client sees it. Can be deleted |
| ACTIVE | Submitted, and at least one service is not final |
| COMPLETED | All services are final and at least one is COMPLETED |
| CANCELLED | All services are CANCELLED |

The project status is calculated by the backend after every service transition and is not set by users directly.
Adding a service to a COMPLETED project is not allowed: the client starts a new project **[ASSUMPTION]**.

---

## 5. Business rules

| ID | Rule | Source |
|---|---|---|
| BR-01 | A client account is only a client. A freelancer cannot be a client: the same email or mobile number cannot be used for a client account and a freelancer / admin account. | Confirmed |
| BR-02 | In Phase 1, freelancers are created only by admins. There is no freelancer self-registration. | Confirmed |
| BR-03 | A freelancer has at least one work role (Designer, Implementer) and may have both. | Confirmed |
| BR-04 | **Eligibility:** a service can be offered only to a freelancer who is active, holds the work role that matches the service type, and is enabled for that catalog service. A city outside the freelancer's coverage gives a warning, not a block **[ASSUMPTION]**. | Role + services confirmed; city [ASSUMPTION] |
| BR-05 | A project has at least one service. The same catalog service cannot appear twice in one project **[ASSUMPTION]**. | Several services confirmed |
| BR-06 | A service has at most one current freelancer at a time **[ASSUMPTION]**. | |
| BR-07 | Only active catalog services can be requested. Stopping a service does not affect services already requested. | Confirmed (add/stop) |
| BR-08 | An implementation service whose "needs a design" is **Yes** must be linked to a design service of the same project, or must include the client's existing design files **[ASSUMPTION: second option]**. | Catalog confirmed |
| BR-09 | A linked implementation service cannot be assigned or started until its design service is COMPLETED, which means the client accepted the final design. | Confirmed |
| BR-10 | **Auto hand-over:** when a design service becomes COMPLETED and its designer holds the Implementer role, each linked implementation service waiting for that design is offered automatically to the same freelancer. Requiring the freelancer to be active and enabled for that implementation service is **[ASSUMPTION]**. | Confirmed |
| BR-11 | **Double acceptance:** for a hand-over offer, the freelancer accepts first and the client approves second. If either declines, the service returns to the admin (SUBMITTED), who chooses the implementer. | Confirmed |
| BR-12 | A service allows at most **3 revision rounds**. The admin may grant more, with a reason. A round is counted each time the client requests changes (T-14), per service over its whole life **[ASSUMPTION: counting]** (OQ-3). | Limit confirmed |
| BR-13 | Only the transitions in §4.2 are allowed, and only by the listed roles. The backend validates both the from-state and the actor. | Confirmed (backend enforces) |
| BR-14 | A reason is mandatory where §4.2 says so. It is stored in the history. | [ASSUMPTION] |
| BR-15 | COMPLETED and CANCELLED are final and cannot be reopened. Further work is a new service or project **[ASSUMPTION]**. | |
| BR-16 | Delivering (T-13, T-15) requires at least one new deliverable (file or link) in that round. | [ASSUMPTION] |
| BR-17 | Ownership: a client acts only on their own projects. A freelancer acts only on services currently offered or assigned to them. | Confirmed (server-side RBAC) |
| BR-18 | Reassignment needs a reason. The previous freelancer loses write access at once. | [ASSUMPTION] |
| BR-19 | Cancelling a design service that has linked implementation services in WAITING_FOR_DESIGN requires the actor to choose: cancel those services too, or (admin only) unlink them (T-22) **[ASSUMPTION]** (OQ-7). | |
| BR-20 | Only the client of a COMPLETED service can rate its freelancer, once per service. | Rating confirmed; once [ASSUMPTION] |
| BR-21 | Budget and expected completion date are information only in Phase 1. There are no quotations, contracts or payments on the platform. | Confirmed |
| BR-22 | A freelancer with active assignments cannot be deactivated until those services are reassigned or cancelled **[ASSUMPTION]**. | |
| BR-23 | Mobile OTP is accepted only for Saudi mobile numbers (+9665…) in Phase 1 **[ASSUMPTION]**. | |
| BR-24 | Project status is derived from its services (§4.4) **[ASSUMPTION]**. | |
| BR-25 | The client must accept the final design before any linked implementation can start. The admin cannot accept on the client's behalf in Phase 1 **[ASSUMPTION]** (OQ-1). | Client acceptance confirmed |
| BR-26 | All admins have the same permissions **[ASSUMPTION]**. | |
| BR-27 | On reassignment, deliverables, the revision counter and the history stay with the service. The new freelancer sees the previous deliverables **[ASSUMPTION]**. | |

---

## 6. Service catalog

### 6.1 Initial services (agreed in session 4. Admins can add, edit or stop any of them)
| Code | Service (EN) | Type | Needs a design first? | Work role |
|---|---|---|---|---|
| D-01 | Interior design (concept + layouts + 3D) | Design | — | Designer |
| D-02 | Space planning / layout only | Design | — | Designer |
| D-03 | 3D visualization / renders | Design | — | Designer |
| D-04 | Interior consultation (site visit / advice) | Design | — | Designer |
| D-05 | Furniture and décor selection (styling) | Design | — | Designer |
| D-06 | Kitchen design | Design | — | Designer |
| D-07 | Lighting design | Design | — | Designer |
| D-08 | Landscape / outdoor design | Design | — | Designer |
| I-01 | Full fit-out (turnkey implementation) | Implementation | **Yes** | Implementer |
| I-02 | Gypsum and ceiling works | Implementation | Optional | Implementer |
| I-03 | Painting and wall finishes | Implementation | Optional | Implementer |
| I-04 | Flooring | Implementation | Optional | Implementer |
| I-05 | Joinery and carpentry (built-in units, doors) | Implementation | Optional | Implementer |
| I-06 | Kitchen supply and installation | Implementation | **Yes** | Implementer |
| I-07 | Furniture installation and setup | Implementation | Optional | Implementer |
| I-08 | Lighting and electrical finishing | Implementation | Optional | Implementer |

Arabic names: to be written by the PM / client and reviewed by the client **[ASSUMPTION: client reviews the Arabic wording]**.

### 6.2 Catalog item fields
Code (unique, cannot be changed), name AR/EN, description AR/EN, type, needs-a-design (implementation only), active
flag, display order, created / updated by and at (AUD-06).

### 6.3 Initial lookups [ASSUMPTION: values proposed by the analyst]
- **Property types:** apartment, villa, duplex, floor / roof annex, office, retail shop, restaurant / café, clinic, hotel / hospitality, other.
- **Design styles:** modern, contemporary, classic, neo-classic, minimalist, industrial, Scandinavian, Arabic / Islamic, Najdi, Hejazi, bohemian, other.
- **Space types:** living room, majlis (men / women), dining, bedroom, master bedroom, kitchen, bathroom, entrance, office room, maid / driver room, outdoor / garden, other.
- **Cities:** Saudi cities list (Riyadh, Jeddah, Makkah, Madinah, Dammam, Khobar, …), managed by the admins.

---

## 7. Notification events

Channels: **IA** = in-app · **EM** = email · **PU** = push (client mobile app only). The recipient list and channels
are **[ASSUMPTION]**. The fact that the three channels exist is confirmed.

| ID | Event | Recipients → channels |
|---|---|---|
| N-01 | Project submitted | Admins → IA, EM |
| N-02 | Service offered to a freelancer (T-03, T-21) | Freelancer → IA, EM |
| N-03 | Freelancer accepted (T-04) | Client → IA, EM, PU · Admins → IA |
| N-04 | Freelancer declined (T-05) | Admins → IA, EM |
| N-05 | Hand-over offer created (T-06) | Freelancer → IA, EM · Admins → IA |
| N-06 | Freelancer accepted hand-over, so client approval is needed (T-08) | Client → IA, EM, PU |
| N-07 | Client approved / declined the implementer (T-09, T-10) | Freelancer → IA, EM · Admins → IA (EM on decline) |
| N-08 | Design completed, implementation waiting for assignment (T-07) | Admins → IA, EM |
| N-09 | Information requested (T-11) | Client → IA, EM, PU |
| N-10 | Client replied (T-12) | Freelancer → IA, EM |
| N-11 | Delivered / re-delivered (T-13, T-15) | Client → IA, EM, PU |
| N-12 | Revision requested (T-14) | Freelancer → IA, EM · Admins → IA |
| N-13 | Revision limit reached | Client → IA · Admins → IA |
| N-14 | Extra revision rounds granted | Client → IA, PU · Freelancer → IA, EM |
| N-15 | Service completed (T-16), with a request to rate | Client → IA, EM, PU · Freelancer → IA, EM · Admins → IA |
| N-16 | Put on hold / resumed (T-17, T-18) | Client → IA, EM, PU · Freelancer → IA, EM |
| N-17 | Service cancelled (T-19, T-20) | Client, freelancer (if any) → IA, EM (+PU client) · Admins → IA |
| N-18 | Reassigned (T-21) | Previous freelancer → IA, EM · Client → IA, PU |
| N-19 | New chat message | Other participants → IA, PU (client). Email digest if unread after 30 min **[ASSUMPTION]** |
| N-20 | Rating received | Freelancer → IA · Admins → IA |
| N-21 | Reminders: offer pending > 48 h; client has not acted for 3 days on DELIVERED, AWAITING_CLIENT or PENDING_CLIENT_APPROVAL | Freelancer / client → IA, EM (+PU client) · Admins → IA |
| N-22 | Account events: freelancer / admin invitation, email verification, password reset, OTP (SMS) | The user → EM or SMS |

---

## 8. Non-functional requirements

Values are **[ASSUMPTION]** unless marked confirmed.

| ID | Category | Requirement |
|---|---|---|
| NFR-01 | Architecture | Web and mobile use one shared ASP.NET Core Web API with PostgreSQL. No business rule lives only in a client app. **Confirmed** |
| NFR-02 | Security | Role-based **and** record-level authorization (ownership, assignment) is enforced on the server on every endpoint. **Confirmed** |
| NFR-03 | Security | HTTPS only. Short-lived access tokens with refresh tokens. Passwords hashed with a modern algorithm (e.g. PBKDF2 / Argon2). Account lockout and rate limits on sign-in. |
| NFR-04 | Security (OTP) | OTP: 4–6 digits, valid for 5 minutes, maximum 5 attempts, 60 s between resends, daily cap per number and per IP to limit SMS cost and abuse. |
| NFR-05 | Files | Uploads are checked for type and size and scanned for malware. Up to 100 MB per file. Allowed types: images (JPG, PNG, HEIC, WEBP), PDF, DWG, DXF, SKP, Office files, ZIP, MP4. Files are served only through short-lived signed links to users allowed to see them. Larger files are shared as links (OQ-6). |
| NFR-06 | Performance | 95% of list and detail API calls respond in under 2 s. Chat messages are delivered in under 3 s. |
| NFR-07 | Capacity | Sized for 5,000 clients, 200 freelancers and 1,000 projects per month in the first year (OQ-6 / volumes to confirm). |
| NFR-08 | Availability | 99.5% monthly. Daily backups kept 30 days. Point-in-time recovery for the database. |
| NFR-09 | Platforms | Web: current Chrome, Edge, Safari and Firefox, responsive (desktop, tablet, phone). Mobile (clients): Flutter for Android 8+ and iOS 15+ **[ASSUMPTION: versions]**. Web for all roles, mobile for clients only: **confirmed**. |
| NFR-10 | Localization | Arabic (RTL) and English (LTR) across web, mobile, email and push. Dates stored in UTC and shown in Asia/Riyadh. **AR/EN/RTL confirmed** |
| NFR-11 | Accessibility | The main flows on the web meet WCAG 2.1 AA. The mobile app supports the platform font scaling and screen readers. |
| NFR-12 | Configurability | Catalog and lookups are data, changed without a release (confirmed for the catalog). The statuses and transitions in §4 are defined in one table-driven place in the backend, so a change does not touch every endpoint. |
| NFR-13 | Privacy | Complies with the Saudi Personal Data Protection Law (PDPL): consent at sign-up, privacy policy and terms (AR/EN), and the right to access and delete (FR-10). Freelancers do not see the client's direct contact details (DA-03). |
| NFR-14 | Data residency | Data and files are hosted in a Saudi cloud region or data centre (OQ-6). |
| NFR-15 | Extensibility | The data model separates **identity (user)** from **roles** (many-to-many) and has a place for **organizations** and **memberships** that Phase 1 does not use, so that later phases need no remodelling (§10). **Client direction, confirmed** |
| NFR-16 | App store compliance | Sign in with Apple on iOS (required when Google sign-in is offered). In-app account deletion. Push permission requested in context. |
| NFR-17 | Reliability | Notifications (email, push, SMS) are sent asynchronously with retries. A failed notification never blocks or rolls back a workflow transition. |
| NFR-18 | Concurrency | Transitions use optimistic concurrency, so two actors cannot move the same service at the same time (e.g. the client accepts while the admin reassigns). The loser gets a clear "status changed, refresh" error. |
| NFR-19 | Observability | Structured logs with a correlation ID, error tracking, and health checks. Security events are logged (AUD-08). |
| NFR-20 | API compatibility | The API is versioned so that older mobile app versions keep working until a forced-update date. |
| NFR-21 | Auditability | History records are append-only (§9). **Confirmed** |

---

## 9. Audit and history

| ID | Requirement | Source |
|---|---|---|
| AUD-01 | Every service status change is recorded: service, from status, to status, **who** (user + role used, or "System"), **when** (UTC), reason, and transition id. | Who / when / from / to confirmed. Role, reason and id [ASSUMPTION] |
| AUD-02 | Every assignment event is recorded: service, **from** freelancer (empty on the first one), **to** freelancer, **who**, **when**, type (admin assignment, hand-over offer, reassignment), and the response (accepted / declined + reason, by freelancer or client, with time). | Who / when / from / to confirmed. The rest [ASSUMPTION] |
| AUD-03 | Automatic actions (T-06, T-07, reminders) are recorded with actor "System" and the event that triggered them (e.g. "design S01 completed"). | [ASSUMPTION] |
| AUD-04 | History is **append-only**. Nobody, admins included, can edit or delete it. It is kept for the life of the platform data (retention: OQ-6). | Append-only confirmed |
| AUD-05 | History is shown as a timeline on the service page. Admins see everything. A freelancer sees their own assignment events and the status changes made while they were assigned. The client sees status changes and the current freelancer, but **not** other freelancers' declines or decline reasons. | [ASSUMPTION] |
| AUD-06 | Changes to the catalog, lookups, freelancer work roles / enabled services and account status are logged (who, when, old value, new value). | [ASSUMPTION] |
| AUD-07 | Revision-limit overrides (extra rounds), hidden chat messages and hidden review comments are logged with who, when and reason. | [ASSUMPTION] |
| AUD-08 | Security events are logged: sign-in success / failure, OTP requests, password resets, account deletion. | [ASSUMPTION] |

---

## 10. Data and extensibility constraints (high level, for the designers of the ERD)

```mermaid
classDiagram
    class User { id; name; email; mobile; language; status }
    class RoleGrant { role: Client|Freelancer|Admin|(later roles) }
    class FreelancerProfile { cities; bio }
    class WorkRole { Designer|Implementer }
    class Organization { (later phase) }
    class Membership { (later phase) }
    class Project { ref; propertyType; location; area; spaces; requirements; styles; budgetFrom/To SAR; expectedDate; status }
    class ProjectService { ref; status; revisionsUsed; revisionsAllowed; resumeTo }
    class CatalogService { code; nameAr/En; type; needsDesign; active }
    class Assignment { type; from; to; by; at; response; reason }
    class StatusHistory { from; to; by; role; at; reason; transitionId }
    class Deliverable { round; file|link; title }
    class ChatMessage { text; attachments; at }
    class Rating { stars; comment; hidden }
    User "1" --> "1..*" RoleGrant
    User "1" --> "0..1" FreelancerProfile
    FreelancerProfile "1" --> "1..2" WorkRole
    FreelancerProfile "*" --> "*" CatalogService : enabled for
    User "1" --> "*" Membership
    Organization "1" --> "*" Membership
    User "1" --> "*" Project : client owns
    Project "1" --> "1..*" ProjectService
    ProjectService "*" --> "1" CatalogService
    ProjectService "0..*" --> "0..1" ProjectService : implementation linked to design
    ProjectService "1" --> "*" Assignment
    ProjectService "1" --> "*" StatusHistory
    ProjectService "1" --> "*" Deliverable
    Project "1" --> "*" ChatMessage
    ProjectService "1" --> "0..1" Rating
```

- `RoleGrant` lets one user hold several roles later. In Phase 1, BR-01 limits a client to the Client role only.
- `Organization` and `Membership` are placeholders that Phase 1 does not use (NFR-15).
- Only `StatusHistory` and `Assignment` are append-only (AUD-04).

---

## 11. Glossary
| Term | Meaning |
|---|---|
| Project | A client's property job (one property) with the Chapter 2 fields. Contains one or more services |
| Project service (service) | One catalog service requested in a project. It is the unit that is assigned, tracked and rated |
| Catalog service | An entry in the admin-managed list of services (D-xx design, I-xx implementation) |
| Freelancer | An independent professional added by an admin, with work role(s) Designer and/or Implementer |
| Work role | The type of work a freelancer may do: Designer (design services), Implementer (implementation services) |
| Offer | A pending assignment that waits for the freelancer to accept or decline (PENDING_ACCEPTANCE) |
| Hand-over offer | An automatic offer of a linked implementation service to the designer who completed the design |
| Double acceptance | For a hand-over offer: the freelancer accepts, then the client approves |
| Linked design | The design service in the same project that an implementation service waits for |
| Delivery / round | One submission of deliverables for client review. For implementation, the site hand-over |
| Revision round | One client request for changes after a delivery (max 3 unless the admin grants more) |
| Deliverable | A file or link delivered by the freelancer |
| OTP | One-time password sent by SMS for mobile sign-in |
| RTL | Right-to-left layout (Arabic) |
| SAR | Saudi riyal |
| PDPL | Saudi Personal Data Protection Law |

---

## 12. Related documents
- [`open-questions.md`](../open-questions.md): questions still open for Phase 1 (v0.2)
- [`models/context-diagram.md`](../models/context-diagram.md)
- [`models/use-cases.md`](../models/use-cases.md)
- [`models/service-state.md`](../models/service-state.md)
- [`models/activity-project-lifecycle.md`](../models/activity-project-lifecycle.md)
- [`../plan/phase-1-scope-draft.md`](../../plan/phase-1-scope-draft.md)
