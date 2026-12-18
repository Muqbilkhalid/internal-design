> ⚠️ **SUPERSEDED (2026-12-17) by [`srs-v0.2.md`](srs-v0.2.md). Do not use this v0.1 document.**

# Requirements Draft (SRS-style) — Internal Designer Service Requests

| Item | Value |
|---|---|
| Version | 0.1 (DRAFT for client review) |
| Date | 2026-12-17 |
| Author | System Analyst (on behalf of pm-product-owner) |
| Status | **Not approved.** Baseline for discussion only |

> **How to read this document**
> - Text marked **[CLIENT]** is a direct statement from the project brief.
> - Text marked **[ASSUMPTION]** is a proposal by the analyst. It must be confirmed or corrected by the client
>   before anything is designed around it.
> - Questions are referenced as **Q-n** and listed in [`open-questions.md`](open-questions.md).

---

## 1. Purpose and scope

### 1.1 Purpose
Provide one internal system where employees request design work, admins route requests to designers, and
everyone can track each request until it is done. **[CLIENT]**

### 1.2 Product overview
- Web app (ReactJS + TypeScript + Vite, client-side routes) and mobile app (Flutter). **[CLIENT]**
- Both apps use the same ASP.NET Core Web API backed by PostgreSQL. **[CLIENT]**
- All business rules, status transitions and role checks are enforced in the backend, never only in the UI. **[CLIENT]**

### 1.3 In scope (proposed)
| # | Item | Source |
|---|---|---|
| S-1 | Submit a design request and choose a service | [CLIENT] |
| S-2 | Admin assigns / reassigns a request to a designer | [CLIENT] assign; reassign [ASSUMPTION] |
| S-3 | Workflow with status tracking until completion | [CLIENT] |
| S-4 | Role-based access: requester, admin, designer | [CLIENT] |
| S-5 | Full history of status changes and assignments (who, when, from, to) | [CLIENT] |
| S-6 | Comments between requester, designer and admin on a request | [ASSUMPTION] |
| S-7 | File attachments (briefs, references, deliverables) | [ASSUMPTION] (Q-20..Q-23) |
| S-8 | In-app + email notifications; push notifications on mobile | [ASSUMPTION] (Q-16..Q-19) |
| S-9 | Service catalog managed by admins (no code change to add a service) | [ASSUMPTION] (Q-1..Q-5) |
| S-10 | Role-filtered request lists and basic dashboards | [ASSUMPTION] (Q-27, Q-28) |

### 1.4 Out of scope (proposed, for the first release)
All items below are **[ASSUMPTION]**; the client may move any of them into scope.
- External (non-employee) requesters; public access.
- Billing, cost centers, chargeback or invoicing (Q-33).
- Time tracking / timesheets for designers.
- Built-in design tools or online proofing/markup of images.
- Integration with design tools (Figma, Adobe CC) or project tools (Jira, Asana, Teams…) (Q-36).
- Designer self-assignment or automatic assignment (Q-12).
- Offline mode in the mobile app.

---

## 2. Roles and permissions

### 2.1 Roles
| Role | Description | Source |
|---|---|---|
| Requester (user) | Employee who submits requests and follows them | [CLIENT] |
| Admin | Assigns requests to designers; manages the workflow | [CLIENT] |
| Designer | Works on assigned requests and delivers the result | [CLIENT] |
| System administrator | Manages users, roles, service catalog, settings | [ASSUMPTION] — merged into Admin in this draft (Q-11) |

**[ASSUMPTION]** A user may hold more than one role (e.g. a designer can also submit requests as a requester). (Q-10)

### 2.2 Permissions matrix — **[ASSUMPTION]** (every cell to be confirmed, Q-9)
Legend: ✔ allowed · Own = only on own requests · Asg = only on requests assigned to them · ✖ not allowed

| Action | Requester | Designer | Admin |
|---|---|---|---|
| Sign in / view own profile | ✔ | ✔ | ✔ |
| Create / edit draft request | ✔ | ✔ (acting as requester) | ✔ (on behalf of someone? Q-13) |
| Submit request | Own | Own | ✔ |
| Cancel request | Own, before work starts | ✖ | ✔ |
| View request | Own | Asg | ✔ all |
| List / search requests | Own | Asg | ✔ all |
| Add comment | Own | Asg | ✔ |
| Upload attachment | Own | Asg | ✔ |
| Assign / reassign designer | ✖ | ✖ | ✔ |
| Reject request (not accepted) | ✖ | ✖ | ✔ |
| Start work / put on hold / ask for info | ✖ | Asg | ✔ (hold/resume only) |
| Deliver for review | ✖ | Asg | ✖ |
| Accept delivery / request revision | Own | ✖ | ✔ accept on behalf |
| View status & assignment history | Own | Asg | ✔ |
| Manage service catalog | ✖ | ✖ | ✔ |
| Manage users & roles | ✖ | ✖ | ✔ (Q-8, Q-11) |
| View reports / dashboards | ✖ | Own workload | ✔ |

---

## 3. Functional requirements

### 3.1 Authentication and users
| ID | Requirement | Source |
|---|---|---|
| FR-01 | Users sign in to web and mobile with the same account. | [CLIENT] (same API); login method [ASSUMPTION] (Q-7) |
| FR-02 | The server determines the user's role(s) and enforces them on every API call. | [CLIENT] |
| FR-03 | Admins can create, deactivate and change roles of users. | [ASSUMPTION] (Q-8) |
| FR-04 | Deactivated users cannot sign in; their requests and history stay intact. | [ASSUMPTION] |

### 3.2 Service catalog
| ID | Requirement | Source |
|---|---|---|
| FR-05 | The requester chooses one service from a catalog when creating a request. | [CLIENT] (one service per request [ASSUMPTION], Q-5) |
| FR-06 | Admins can add, edit and deactivate services without a new release. | [ASSUMPTION] (Q-2) |
| FR-07 | Each service may define extra request fields (e.g. size, language, quantity). | [ASSUMPTION] (Q-3) |
| FR-08 | Each service may define a default turnaround time used to suggest a due date. | [ASSUMPTION] (Q-24) |
| FR-09 | Deactivated services cannot be chosen for new requests but remain visible on old ones. | [ASSUMPTION] |

### 3.3 Requests
| ID | Requirement | Source |
|---|---|---|
| FR-10 | A requester can create a request with: service, title, description/brief, desired due date, priority, attachments. | [ASSUMPTION] field list (Q-4) |
| FR-11 | A request can be saved as Draft and submitted later. | [ASSUMPTION] (Q-14) |
| FR-12 | Each request gets a unique human-readable reference (e.g. `DSR-2026-00042`). | [ASSUMPTION] |
| FR-13 | The requester can edit the request only until it is assigned; after that, changes go through comments. | [ASSUMPTION] (Q-15) |
| FR-14 | The requester can cancel before work starts; an admin can cancel any non-final request. Both with a reason. | [ASSUMPTION] |
| FR-15 | Each role sees a filtered list (own / assigned / all) with search and filters by status, service, designer, dates. | [ASSUMPTION] |

### 3.4 Assignment
| ID | Requirement | Source |
|---|---|---|
| FR-16 | An admin assigns a submitted request to a designer. | [CLIENT] |
| FR-17 | An admin can reassign a request to another designer, with a reason. | [ASSUMPTION] |
| FR-18 | When assigning, the admin sees each designer's current open workload. | [ASSUMPTION] |
| FR-19 | A request has exactly one responsible designer at a time. | [ASSUMPTION] (Q-12) |
| FR-20 | An admin can reject a submitted request with a mandatory reason. | [ASSUMPTION] |

### 3.5 Workflow and status tracking
| ID | Requirement | Source |
|---|---|---|
| FR-21 | A request moves through defined statuses until completion, and its current status is visible to everyone who can see it. | [CLIENT] |
| FR-22 | Only the transitions in the approved transition table are allowed; the backend rejects any other. | [CLIENT] rule; table is [ASSUMPTION] (§4) |
| FR-23 | Each transition is allowed only to the roles listed in the transition table. | [CLIENT] rule; roles are [ASSUMPTION] |
| FR-24 | Some transitions require a reason (reject, cancel, hold, ask for info, revision, reassign). | [ASSUMPTION] |
| FR-25 | A designer can ask the requester for more information; the request waits until the requester replies. | [ASSUMPTION] |
| FR-26 | The designer delivers the work (files and/or link); the requester accepts it or requests a revision. | [ASSUMPTION] (Q-6) |
| FR-27 | If the requester does not respond to a delivery within N working days, the request is auto-completed. | [ASSUMPTION] (Q-26) |
| FR-28 | Statuses and transition rules are stored as data/configuration so they can change after client confirmation. | [ASSUMPTION] |

### 3.6 Communication and files
| ID | Requirement | Source |
|---|---|---|
| FR-29 | Users with access to a request can add comments; comments are time-stamped and cannot be deleted. | [ASSUMPTION] |
| FR-30 | Users can attach files to a request and to comments; deliverable files are marked as deliverables. | [ASSUMPTION] (Q-20..Q-23) |
| FR-31 | Admins and designers can mark a comment as internal (hidden from the requester). | [ASSUMPTION] (Q-34) |

### 3.7 Notifications
| ID | Requirement | Source |
|---|---|---|
| FR-32 | Notify on: new submission (admins), assignment (designer + requester), every status change (requester), info requested (requester), delivery (requester), new comment (other parties). | [ASSUMPTION] (Q-16) |
| FR-33 | Notifications are shown in-app; email and mobile push are also sent. | [ASSUMPTION] (Q-17, Q-18) |
| FR-34 | Reminder before a due date and alert when a request is overdue. | [ASSUMPTION] (Q-25) |

### 3.8 Reporting
| ID | Requirement | Source |
|---|---|---|
| FR-35 | Admin dashboard: counts by status, by service, by designer; overdue list. | [ASSUMPTION] (Q-27) |
| FR-36 | Average turnaround time per service and per designer. | [ASSUMPTION] |
| FR-37 | Export the filtered request list to CSV/Excel. | [ASSUMPTION] (Q-28) |

---

## 4. Proposed DRAFT status list and transitions — **[ASSUMPTION]**

> **The whole of section 4 is an assumption.** The client said statuses and transition rules are not finalized
> (Q-6). Nothing in design or code should hard-code these values until they are confirmed.
> Diagram: [`models/request-state-draft.md`](models/request-state-draft.md).

### 4.1 Statuses
| Code | Name | Meaning | Final? |
|---|---|---|---|
| DRAFT | Draft | Created, not yet submitted (only the requester sees it) | No |
| SUBMITTED | Submitted | Waiting for an admin to review and assign | No |
| ASSIGNED | Assigned | Designer assigned, work not started | No |
| IN_PROGRESS | In progress | Designer is working on it | No |
| AWAITING_INFO | Awaiting requester info | Designer needs input from the requester | No |
| ON_HOLD | On hold | Paused by designer/admin for another reason | No |
| IN_REVIEW | Delivered / in review | Deliverable sent; requester reviews | No |
| REVISION_REQUESTED | Revision requested | Requester asked for changes | No |
| COMPLETED | Completed | Accepted (or auto-accepted) | Yes |
| REJECTED | Rejected | Admin declined the request | Yes |
| CANCELLED | Cancelled | Withdrawn by requester or admin | Yes |

### 4.2 Transition table
| # | From | To | Trigger | Allowed roles | Reason required |
|---|---|---|---|---|---|
| T-01 | DRAFT | SUBMITTED | Submit | Requester (owner) | No |
| T-02 | DRAFT | (deleted) | Discard draft | Requester (owner) | No |
| T-03 | SUBMITTED | ASSIGNED | Assign designer | Admin | No |
| T-04 | SUBMITTED | REJECTED | Reject | Admin | Yes |
| T-05 | SUBMITTED | CANCELLED | Cancel | Requester (owner), Admin | Yes |
| T-06 | ASSIGNED | ASSIGNED | Reassign designer | Admin | Yes |
| T-07 | ASSIGNED | IN_PROGRESS | Start work | Assigned designer | No |
| T-08 | ASSIGNED | CANCELLED | Cancel | Requester (owner), Admin | Yes |
| T-09 | IN_PROGRESS | AWAITING_INFO | Ask for info | Assigned designer | Yes (the question) |
| T-10 | AWAITING_INFO | IN_PROGRESS | Requester replies | Requester (owner); automatic on reply | No |
| T-11 | IN_PROGRESS | ON_HOLD | Put on hold | Assigned designer, Admin | Yes |
| T-12 | ON_HOLD | IN_PROGRESS | Resume | Assigned designer, Admin | No |
| T-13 | IN_PROGRESS | IN_REVIEW | Deliver | Assigned designer | No (at least one deliverable required) |
| T-14 | IN_REVIEW | COMPLETED | Accept | Requester (owner), Admin | No |
| T-15 | IN_REVIEW | COMPLETED | Auto-accept after N working days | System | No |
| T-16 | IN_REVIEW | REVISION_REQUESTED | Request revision | Requester (owner) | Yes |
| T-17 | REVISION_REQUESTED | IN_PROGRESS | Start revision | Assigned designer | No |
| T-18 | IN_PROGRESS, AWAITING_INFO, ON_HOLD, REVISION_REQUESTED | CANCELLED | Cancel | Admin | Yes |
| T-19 | IN_PROGRESS, AWAITING_INFO, ON_HOLD, REVISION_REQUESTED | (unchanged) | Reassign designer | Admin | Yes |

Business rules attached to the table — all **[ASSUMPTION]**:
- BR-01: Final states (COMPLETED, REJECTED, CANCELLED) cannot be left; no reopening (Q-6c).
- BR-02: The number of revision rounds is not limited (Q-6d).
- BR-03: Reassignment does not change the status (T-06, T-19) but is recorded in the assignment history.
- BR-04: Every transition writes exactly one status-history record (§6).
- BR-05: A request cannot reach IN_PROGRESS without an assigned designer.
- BR-06: A requester can only act on their own requests; a designer only on requests currently assigned to them.

---

## 5. Non-functional requirements
All values are **[ASSUMPTION]** unless marked **[CLIENT]**.

| ID | Category | Requirement |
|---|---|---|
| NFR-01 | Architecture | Web and mobile use one shared Web API; no business rule lives only in a client. **[CLIENT]** |
| NFR-02 | Security | Role-based authorization enforced on the server on every endpoint and every record (ownership / assignment checks). **[CLIENT]** |
| NFR-03 | Security | HTTPS only; short-lived access tokens; if local accounts are used, passwords hashed with a modern algorithm. |
| NFR-04 | Security | Uploaded files are type- and size-checked and served only to users who can see the request. |
| NFR-05 | Performance | List and detail calls respond in < 2 s for 95% of calls with up to 50 000 requests stored. (Q-31) |
| NFR-06 | Capacity | Up to ~500 users and ~20 designers. (Q-31) |
| NFR-07 | Availability | 99.5% during business hours; daily database backup with 30-day retention. (Q-32) |
| NFR-08 | Platforms | Responsive web (desktop + tablet, current Chrome/Edge/Safari/Firefox); mobile app for Android and iOS. (Q-30) |
| NFR-09 | Localization | UI in Arabic (RTL) and English (LTR); dates stored in UTC, shown in the user's time zone. (Q-29) |
| NFR-10 | Accessibility | Web meets WCAG 2.1 AA for the main flows. |
| NFR-11 | Auditability | History records are append-only; nobody, including admins, can edit or delete them. |
| NFR-12 | Maintainability | Statuses, transitions and services are data/configuration, not hard-coded. |
| NFR-13 | Privacy | Requesters see only their own requests; personal data limited to name, email, department. |

---

## 6. Audit and history requirements
| ID | Requirement | Source |
|---|---|---|
| AUD-01 | Record every status change: request, from status, to status, who (user + role used), when (UTC), reason. | [CLIENT] who/when/from/to; role + reason [ASSUMPTION] |
| AUD-02 | Record every assignment and reassignment: request, from designer (empty on first assignment), to designer, who, when, reason. | [CLIENT] who/when/from/to; reason [ASSUMPTION] |
| AUD-03 | Automatic transitions (e.g. auto-accept) are recorded with actor = "System". | [ASSUMPTION] |
| AUD-04 | History is append-only and kept for the life of the request (retention: Q-35). | [ASSUMPTION] |
| AUD-05 | History is shown on the request page as a timeline to everyone who can see the request. | [ASSUMPTION] |
| AUD-06 | Changes to the service catalog and to user roles are also logged (who, when, old value, new value). | [ASSUMPTION] |

---

## 7. Candidate service catalog — **[ASSUMPTION]**
> Placeholder only, to make forms and flows concrete. The real catalog must come from the client (Q-1).

| Code | Service | Example extra fields | Suggested turnaround |
|---|---|---|---|
| SRV-01 | Social media post / banner | Platforms, sizes, language, copy text | 3 working days |
| SRV-02 | Presentation design | Number of slides, use company template? | 5 working days |
| SRV-03 | Print material (flyer, brochure, poster) | Size, quantity, print vendor | 7 working days |
| SRV-04 | Event branding (backdrop, roll-up, badges) | Event date, list of items | 10 working days |
| SRV-05 | Infographic | Data source, orientation | 5 working days |
| SRV-06 | Logo / visual identity | Usage, variants needed | 15 working days |
| SRV-07 | Video / motion graphic | Duration, voice-over, subtitles | 10 working days |
| SRV-08 | Photo editing / retouching | Number of images | 2 working days |
| SRV-09 | Other (free description) | — | Set by admin |

---

## 8. Suggested phase split — **[ASSUMPTION]**

| Phase | Content | Requirements |
|---|---|---|
| **Phase 1 – MVP** | Sign-in and roles; admin-managed service catalog (no custom fields yet); create / submit / cancel request; admin assign / reassign / reject; designer status updates; deliver and accept / request revision; comments; attachments; status & assignment history timeline; in-app + email notifications; role-filtered lists. **Web app first.** | FR-01..06, FR-09..17, FR-19..26, FR-28..30, FR-32, FR-33 (in-app + email); NFR-01..07, 11..13; AUD-01..05 |
| **Phase 2** | Flutter mobile app on the same API, with push notifications; due dates, reminders and overdue alerts; auto-accept; designer workload view; custom fields per service; Arabic/English + RTL if not in MVP. | FR-07, 08, 18, 27, 33 (push), 34; NFR-08, 09, 10 |
| **Phase 3** | Dashboards and reports, export, internal comments, catalog/role audit log, integrations. | FR-31, 35..37; AUD-06 |

- If Arabic is required at launch (Q-29), localization and RTL move into Phase 1: retrofitting RTL later is costly.
- If mobile is required at launch (Q-30), Phase 1 should include a reduced mobile scope (list, view, comment,
  status actions).

---

## 9. Related documents
- [`open-questions.md`](open-questions.md): questions the client must answer
- [`models/context-diagram.md`](models/context-diagram.md)
- [`models/use-cases.md`](models/use-cases.md)
- [`models/request-state-draft.md`](models/request-state-draft.md)
