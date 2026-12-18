# Software Requirements Specification: Interior Design & Fit-out Platform, Phase 1

| Item | Value |
|---|---|
| Version | **0.2** (requirements baseline for Phase 1, the first release) |
| Date | 2026-12-17 |
| Author | System Analyst (for pm-product-owner) |
| Status | Draft baseline. The Phase 1 scope was agreed by the client in session 4. Items marked **[ASSUMPTION]** still need client confirmation |
| Supersedes | `requirements-draft.md` v0.1 (internal company design-request tool, now obsolete) |

## Change log
| Version | Date | Change |
|---|---|---|
| 0.2 | 2026-12-17 | Full rewrite. The product is now a KSA platform for interior design and fit-out: clients, freelancers (Designer / Implementer) and platform admins. New roles, project model with several services, per-service workflow with auto hand-over and double acceptance, 16-service catalog, chat, ratings, AR/EN. |
| 0.1 | 2026-12-17 | Internal design-request tool (superseded). |

> **How to read this document**
> - Anything without a label is **confirmed** by the client (brief, session 3 answers, session 4 confirmations,
>   agreed scope draft).
> - **[ASSUMPTION]** = analyst proposal, not confirmed by the client. Do not build anything that is hard to change
>   around it until it is confirmed. The questions that are still open are in [`open-questions.md`](open-questions.md) (OQ-n).
> - Sources: [`client-brief.md`](client-brief.md), [`../plan/phase-1-scope-draft.md`](../plan/phase-1-scope-draft.md),
>   [`../plan/minutes/2026-12-17.md`](../plan/minutes/2026-12-17.md).

---

## 1. Introduction

### 1.1 Purpose
This SRS defines what Phase 1 of the platform must do. It is the baseline for UX design, API and database design,
development and testing.

### 1.2 Product vision (long term)
The long-term goal is one digital ecosystem for the interior design and fit-out industry. It connects clients, designers, design companies,
consultants, contractors, suppliers, manufacturers, logistics and maintenance providers, and covers the project
lifecycle from the client's first requirements to delivery, warranty and maintenance. One user may hold several
roles and belong to several organizations. The platform does not replace design software (AutoCAD, Revit, SketchUp,
3ds Max). It links design outputs to the business process.

### 1.3 Phase 1 goal
A **client** in Saudi Arabia creates a **project** and requests one or more **design** and/or **implementation**
services. A **platform admin** assigns each service to a **freelancer**, who accepts or declines. Each service is tracked
through its workflow until completion. Implementation that depends on a design starts only after the client accepts the
final design.

### 1.4 Product overview
- Web app: React + TypeScript + Vite, client-side routes. Used by all roles.
- Mobile app: Flutter (Android + iOS). **Clients only.**
- Backend: one ASP.NET Core Web API shared by web and mobile, with a PostgreSQL database.
- All business rules, status transitions and authorization are enforced in the backend.

### 1.5 In scope (Phase 1)
| # | Item |
|---|---|
| S-01 | Client sign-up and sign-in: email + password, mobile + OTP (Saudi SMS provider), Google, Apple |
| S-02 | Admin creates freelancer accounts and sets their work roles (Designer / Implementer) and the services they may do |
| S-03 | Client project with all Chapter 2 fields |
| S-04 | Several services per project (design only, implementation only, or both), each tracked separately |
| S-05 | Service catalog managed by admins (add, edit, stop). Starts with 16 services (§6) |
| S-06 | Admin assigns each service. The freelancer accepts or declines |
| S-07 | Design → implementation hand-over, including the auto hand-over and double acceptance |
| S-08 | Per-service status workflow, with a full append-only history of status changes and assignments |
| S-09 | Deliverables (uploaded files and links). Up to 3 revision rounds, and the admin can allow more |
| S-10 | Chat per project (client, freelancer(s), admin) |
| S-11 | Notifications: in-app, email, and push for the client mobile app |
| S-12 | Client rates and reviews the freelancer after a service is completed |
| S-13 | Arabic and English with RTL. KSA market. Currency SAR |

### 1.6 Out of scope (later phases)
The order of the later phases is not decided **[ASSUMPTION: order to be planned by the PM]**.
- Organizations and their workspaces (employees, departments, branches, customers, permissions).
- Freelancer self-registration and verification.
- Marketplace, public business profiles and portfolios.
- Products, purchasing, suppliers, manufacturers and logistics.
- Quotations, contracts, payments, invoices and financial records (in Phase 1, payments happen outside the platform).
- Other stakeholder roles: consultant, contractor company, supplier, manufacturer, logistics, maintenance.
- Warranty and maintenance.
- Mobile app for freelancers and admins.
- Self-service reports and exports beyond the Phase 1 dashboards **[ASSUMPTION]**.

**Design constraint:** Phase 1 must not block the later model. The data model must allow one user to hold several
roles, organizations with several business activities, and users belonging to several organizations (§10, NFR-15).

---

## 2. Users, roles and permissions

### 2.1 Roles
| Role | Who | Channels | Created by |
|---|---|---|---|
| **Client** | A person who wants to design, renovate, furnish or fit out a property. Is **only** a client. | Web + Flutter mobile | Self sign-up |
| **Freelancer** | An independent professional with one or more **work roles**: **Designer** and/or **Implementer**. Cannot be a client. | Web only | Platform admin |
| **Platform admin** | Member of the platform team. There are several. Manages freelancers, the catalog and assignments, and follows every project. | Web only | Another platform admin **[ASSUMPTION: all admins have equal rights, there is no super-admin; first admin created at deployment]** |
| *System* | Automatic actions: auto hand-over, release after design, reminders. | — | — |

### 2.2 Work roles (freelancer)
| Work role | May be assigned to | Notes |
|---|---|---|
| Designer | Services of type **Design** (D-xx) | |
| Implementer | Services of type **Implementation** (I-xx) | Delivery = site hand-over |

A freelancer has at least one work role and may have both. The admin also enables the **specific catalog services**
each freelancer may be assigned to (scope draft §3).

### 2.3 Permissions matrix
Legend: ✔ allowed · **Own** = own projects only · **Asg** = only services currently assigned to them (including a
pending offer) · ✖ not allowed. Every cell is enforced by the API. **[ASSUMPTION]** applies to the cells marked *.

| Action | Client | Freelancer | Admin |
|---|---|---|---|
| Sign up (self) | ✔ | ✖ (created by admin) | ✖ |
| Sign in, manage own profile and language | ✔ | ✔ | ✔ |
| Delete own account* | ✔ | ✖ (admin deactivates) | ✖ |
| Create / edit / submit project | Own | ✖ | ✖* |
| Add a service to an active project* | Own | ✖ | ✖ |
| View project details | Own | Projects with an Asg service | ✔ all |
| Cancel a service | Own, before work starts* | ✖ | ✔ any non-final state |
| Assign / reassign freelancer | ✖ | ✖ | ✔ |
| Accept / decline an assignment or hand-over offer | ✖ | Asg | ✖ |
| Approve / decline the hand-over implementer | Own | ✖ | ✖ |
| Ask client for information | ✖ | Asg | ✖ |
| Reply to an information request | Own | ✖ | ✖ |
| Upload deliverables and deliver | ✖ | Asg | ✖ |
| Accept delivery / request revision | Own | ✖ | ✖* (OQ-1) |
| Grant extra revision rounds | ✖ | ✖ | ✔ |
| Put on hold / resume | ✖ | ✖ | ✔ |
| Chat in a project | Own | Projects with an Asg service* | ✔ all |
| Rate and review a freelancer | Own, completed services | ✖ | Hide a review comment* |
| View status and assignment history | Own (client view, §9 AUD-05) | Asg (own assignments) | ✔ full |
| Manage freelancers (create, roles, services, deactivate) | ✖ | ✖ | ✔ |
| Manage service catalog and lookups | ✖ | ✖ | ✔ |
| Manage admin accounts* | ✖ | ✖ | ✔ |
| Deactivate a client account* | ✖ | ✖ | ✔ |
| Dashboards | Own projects | Own work and ratings | ✔ platform-wide |

### 2.4 Data access rules
- **DA-01** A client sees only their own projects.
- **DA-02** A freelancer sees a project (fields, reference files, chat) only while they have a pending offer or a
  current assignment on at least one of its services. After reassignment they keep read-only access to their own past
  deliverables and history, but not to new chat messages **[ASSUMPTION]**.
- **DA-03** A freelancer does not see the client's email or mobile number. All contact goes through the platform
  chat **[ASSUMPTION]** (OQ-4).
- **DA-04** Admins see everything.

---

## 3. Functional requirements

### 3.1 Accounts and authentication
| ID | Requirement |
|---|---|
| FR-01 | A client can sign up and sign in with **email + password**. The email is verified by a link or code before the first project is submitted **[ASSUMPTION: verification timing]**. |
| FR-02 | A client can sign up and sign in with a **Saudi mobile number + one-time password (OTP)** sent by SMS through a Saudi SMS provider. |
| FR-03 | A client can sign up and sign in with **Google** and with **Apple**. |
| FR-04 | One person has one account. Sign-in methods with the same verified email or mobile are linked to that account **[ASSUMPTION]**. With Apple "Hide my email", the account is matched by the Apple ID only. |
| FR-05 | Self sign-up always creates a **Client** account. Signing up with an email or mobile that belongs to a freelancer or admin is refused (BR-01). |
| FR-06 | Freelancer and admin accounts are created by an admin. The person gets an invitation email to set a password. They may also sign in with Google, Apple or mobile OTP if it matches their registered email or mobile **[ASSUMPTION]**. |
| FR-07 | Password reset by email link. Mobile OTP needs no password. |
| FR-08 | Admin accounts must use a second factor (OTP by SMS or email) **[ASSUMPTION]**. |
| FR-09 | The server loads the user's role(s) at sign-in and checks them on every API call (NFR-02). |
| FR-10 | A client can delete their account from the web and mobile app (required by app stores). Personal data is anonymized. Projects, history and ratings are kept in anonymized form **[ASSUMPTION]**. Deletion is refused while a service is IN_PROGRESS, AWAITING_CLIENT, DELIVERED or REVISION **[ASSUMPTION]**. |
| FR-11 | A user chooses the interface language (Arabic / English). It is also used for their emails and push messages. |

### 3.2 User management (admin)
| ID | Requirement |
|---|---|
| FR-12 | An admin creates a freelancer with: full name, email, mobile, city / cities covered **[ASSUMPTION]**, short bio **[ASSUMPTION]**, work role(s), and the catalog services they may do. |
| FR-13 | An admin can edit a freelancer's work roles and enabled services, and can deactivate or reactivate them. A freelancer who has active assignments cannot be deactivated until the admin reassigns or cancels those services **[ASSUMPTION]**. |
| FR-14 | An admin can create and deactivate other admin accounts **[ASSUMPTION]**. |
| FR-15 | An admin can view clients and deactivate or reactivate a client account **[ASSUMPTION]**. |
| FR-16 | Deactivated users cannot sign in. Their data and history stay intact. |
| FR-17 | The freelancer list shows work roles, enabled services, cities, open workload (number of active assignments) and average rating, with filters on these fields. |

### 3.3 Service catalog and lookups
| ID | Requirement |
|---|---|
| FR-18 | The catalog starts with the 16 services in §6. |
| FR-19 | An admin can add and edit a service: code, name (AR/EN), description (AR/EN), type (Design / Implementation), "needs a design first" (Yes / Optional, implementation only), display order. Type cannot change once the service has been used **[ASSUMPTION]**. |
| FR-20 | An admin can **stop** (deactivate) and reactivate a service. A stopped service cannot be chosen for new requests. Services already requested continue normally. |
| FR-21 | An admin manages the project lookup lists: property types, design styles, space types and cities, all in AR/EN **[ASSUMPTION: managed lists; initial values in §6.3]**. |

### 3.4 Projects (client)
| ID | Requirement |
|---|---|
| FR-22 | A client creates a project with all the Chapter 2 fields:<br>a) **Property type** (lookup) and **location**: city (KSA), district, address text, optional map pin **[ASSUMPTION: map pin]**;<br>b) **Dimensions and spaces**: total area (m²), number of floors, list of spaces (space type, count, optional area);<br>c) **Project requirements** (free text);<br>d) **Preferred design styles** (multi-select lookup, plus free text);<br>e) **Expected budget in SAR** (from–to range **[ASSUMPTION]**);<br>f) **Expected completion date** (must be in the future);<br>g) **Reference images and documents** (uploads and links);<br>h) **Required services** (§3.5). "Required products" are captured as free-text notes only, because products and purchasing are out of scope **[ASSUMPTION]**. |
| FR-23 | Mandatory to submit **[ASSUMPTION]**: project title, property type, city, total area, requirements text, at least one service. Everything else is optional. |
| FR-24 | A client can save a project as **Draft**, edit it and submit it later. A draft can be deleted **[ASSUMPTION]**. |
| FR-25 | Every project gets a unique reference such as `PRJ-2026-000123`, and each of its services a reference such as `PRJ-2026-000123-S02` **[ASSUMPTION: format]**. |
| FR-26 | After submission, the client can edit project fields and add references until the first service reaches IN_PROGRESS. After that, changes are requested in the chat **[ASSUMPTION]**. |
| FR-27 | The client can add services to a project while it is active **[ASSUMPTION]**. Each new service starts its own workflow. |
| FR-28 | The client sees a project page with every service, its status, freelancer, deliverables, history timeline (client view) and chat. |

### 3.5 Project services
| ID | Requirement |
|---|---|
| FR-29 | A project contains one or more services from the active catalog: design only, implementation only, or both. |
| FR-30 | For each implementation service whose "needs a design first" is **Yes**, the client must either (a) link it to a design service in the same project, or (b) attach their existing design files **[ASSUMPTION: option b]** (OQ-2). |
| FR-31 | For an implementation service whose "needs a design first" is **Optional**, the client may link it to a design service in the same project or leave it unlinked. |
| FR-32 | An implementation service is linked to at most one design service. Several implementation services may be linked to the same design service **[ASSUMPTION]**. |
| FR-33 | Each service is tracked separately: status, current freelancer, deliverables, revision counter, history and rating. |
| FR-34 | The client may add a note per service (specific requirements for that service). |

### 3.6 Assignment and acceptance
| ID | Requirement |
|---|---|
| FR-35 | Admins see a queue of services in SUBMITTED, oldest first, with project summary, city and service. |
| FR-36 | An admin assigns a SUBMITTED service to an **eligible** freelancer (BR-04). The service goes to PENDING_ACCEPTANCE and the freelancer is notified. |
| FR-37 | The freelancer sees the offer with the project details and reference files, and **accepts** or **declines**. A decline needs a reason and returns the service to SUBMITTED for the admin. |
| FR-38 | When assigning, the admin sees for each candidate: work roles, enabled services, cities, open workload, average rating and past declines on this project **[ASSUMPTION]**. |
| FR-39 | An admin can **reassign** a service in any non-final state after assignment, with a reason. The new freelancer must accept (PENDING_ACCEPTANCE). Deliverables and the revision counter are kept (BR-27). |
| FR-40 | A pending offer has no automatic expiry. A reminder goes to the freelancer and the admins after 48 hours **[ASSUMPTION]** (OQ-8). |

### 3.7 Work, deliverables and revisions
| ID | Requirement |
|---|---|
| FR-41 | The assigned freelancer can **ask the client for information** with a question. The service moves to AWAITING_CLIENT until the client replies through the "reply" action. |
| FR-42 | The freelancer uploads deliverables (files) and/or adds **links** (e.g. cloud folder, 3D viewer), each with a title and optional note. Deliverables are grouped by delivery round (Delivery 1, 2, …). |
| FR-43 | The freelancer **delivers** a round (at least one file or link). The service goes to DELIVERED and the client is notified. For implementation services, "delivered" means **site hand-over**, and the freelancer may attach hand-over photos and documents. |
| FR-44 | The client reviews a delivery and either **accepts** it (service → COMPLETED) or **requests a revision** with comments (service → REVISION). For implementation, the client accepts the site hand-over in the app. |
| FR-45 | A service allows **3 revision rounds**. When the limit is reached the client can only accept, or ask the admin (in the chat) for more rounds. |
| FR-46 | An admin can grant extra revision rounds to a service, with a reason. The grant is logged (AUD-07). |
| FR-47 | Deliverables cannot be deleted after delivery. A freelancer can remove an undelivered draft file **[ASSUMPTION]**. |

### 3.8 Design → implementation hand-over
| ID | Requirement |
|---|---|
| FR-48 | When the project is submitted, an implementation service linked to a design service that is not COMPLETED starts in **WAITING_FOR_DESIGN**. It cannot be assigned. |
| FR-49 | When the client accepts the final design (design service → COMPLETED), the system processes each linked implementation service in WAITING_FOR_DESIGN: |
| | a) **Auto hand-over:** if the designer holds the **Implementer** role (and is active and enabled for that implementation service **[ASSUMPTION]**), the system offers the implementation to the same freelancer (PENDING_ACCEPTANCE, marked "hand-over offer"). |
| | b) Otherwise the service goes to SUBMITTED and the admins are notified to choose an implementer. |
| FR-50 | **Double acceptance:** the freelancer accepts the hand-over offer first. The service then goes to PENDING_CLIENT_APPROVAL and the client is asked to approve this freelancer as implementer. When the client approves, the service goes to IN_PROGRESS. |
| FR-51 | If the freelancer declines the hand-over offer, or the client declines the implementer, the service goes to SUBMITTED and the admin chooses the implementer. |
| FR-52 | When several implementation services are linked to the same design, each gets its own hand-over offer and approval **[ASSUMPTION]**. The client may approve them together in one screen **[ASSUMPTION]**. |

### 3.9 Chat
| ID | Requirement |
|---|---|
| FR-53 | Each submitted project has one chat. The participants are the client, the freelancers with access under DA-02, and all admins. |
| FR-54 | Messages are text plus attachments (images, documents) **[ASSUMPTION: attachments]**. Each message shows its sender, role and time. Messages cannot be edited or deleted, but an admin can hide an abusive message, and the hiding is logged **[ASSUMPTION]**. |
| FR-55 | Unread counters per project. New messages trigger notifications (§7, N-19). |
| FR-56 | The chat is near real-time on web and mobile (messages appear within a few seconds without a refresh) **[ASSUMPTION]**. |

### 3.10 Notifications
| ID | Requirement |
|---|---|
| FR-57 | The system sends the notifications in §7 through **in-app**, **email** and, for clients with the mobile app, **push**. |
| FR-58 | In-app notifications have a list, unread counter and mark-as-read, and each one links to the related project or service. |
| FR-59 | A user can turn off email for chat messages and reminders. Workflow notifications cannot be turned off **[ASSUMPTION]**. |
| FR-60 | Notification texts follow the recipient's language (FR-11). |

### 3.11 Ratings and reviews
| ID | Requirement |
|---|---|
| FR-61 | When a service reaches COMPLETED, the client is asked to rate the freelancer: **1–5 stars** plus an optional comment **[ASSUMPTION: scale]**. |
| FR-62 | One rating per completed service. It cannot be changed after submission **[ASSUMPTION]**. |
| FR-63 | Ratings are visible to the freelancer concerned and to admins, not to other clients (there is no marketplace in Phase 1) **[ASSUMPTION]** (OQ-5). The freelancer's average is used in assignment (FR-38). |
| FR-64 | An admin can hide a review comment that breaks the platform rules. The star value stays, and the action is logged **[ASSUMPTION]**. |

### 3.12 Tracking, lists and dashboards
| ID | Requirement |
|---|---|
| FR-65 | Every user has a role-filtered list (client: own projects; freelancer: offers and assignments; admin: all) with search and filters by status, service, type, city, freelancer and dates. |
| FR-66 | Every service page shows a history timeline (§9). |
| FR-67 | Admin dashboard: services by status, the queue waiting for assignment, pending offers older than 48 h, services on hold, revision-limit cases, and per-freelancer workload and rating **[ASSUMPTION: content]**. |
| FR-68 | Freelancer dashboard: pending offers, active work, items awaiting the client, completed work, average rating. |

### 3.13 Localization and market
| ID | Requirement |
|---|---|
| FR-69 | The whole UI, emails, push and SMS texts are available in Arabic (RTL) and English (LTR). |
| FR-70 | Amounts are in SAR. Dates are Gregorian, with Hijri shown next to them as an option **[ASSUMPTION]**. Time zone is Asia/Riyadh. Mobile numbers use the +966 format. |
| FR-71 | Catalog items and lookups have AR and EN names. User-entered text is stored as typed (no translation). |

---

## 4. Service workflow (state machine)

Each **project service** has its own lifecycle. The diagram is in [`models/service-state.md`](models/service-state.md).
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
- [`open-questions.md`](open-questions.md): questions still open for Phase 1 (v0.2)
- [`models/context-diagram.md`](models/context-diagram.md)
- [`models/use-cases.md`](models/use-cases.md)
- [`models/service-state.md`](models/service-state.md)
- [`models/activity-project-lifecycle.md`](models/activity-project-lifecycle.md)
- [`../plan/phase-1-scope-draft.md`](../plan/phase-1-scope-draft.md)
