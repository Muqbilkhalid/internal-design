<!-- Part 1 of 2 of srs-v0.2.md (analysis/srs-v0.2.md). Contents: ../srs-v0.2.md -->
## Change log
| Version | Date | Change |
|---|---|---|
| 0.2 | 2026-12-17 | Full rewrite. The product is now a KSA platform for interior design and fit-out: clients, freelancers (Designer / Implementer) and platform admins. New roles, project model with several services, per-service workflow with auto hand-over and double acceptance, 16-service catalog, chat, ratings, AR/EN. |
| 0.1 | 2026-12-17 | Internal design-request tool (superseded). |

> **How to read this document**
> - Anything without a label is **confirmed** by the client (brief, session 3 answers, session 4 confirmations,
>   agreed scope draft).
> - **[ASSUMPTION]** = analyst proposal, not confirmed by the client. Do not build anything that is hard to change
>   around it until it is confirmed. The questions that are still open are in [`open-questions.md`](../open-questions.md) (OQ-n).
> - Sources: [`client-brief.md`](../client-brief.md), [`../plan/phase-1-scope-draft.md`](../../plan/phase-1-scope-draft.md),
>   [`../plan/minutes/2026-12-17.md`](../../plan/minutes/2026-12-17.md).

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

