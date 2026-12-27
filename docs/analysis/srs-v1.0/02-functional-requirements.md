<!-- Part 2 of 5 of srs-v1.0.md (analysis/srs-v1.0.md). Contents: ../srs-v1.0.md -->
## 3. Functional requirements

### 3.1 Accounts and authentication
| ID | Requirement |
|---|---|
| FR-01 | A client can sign up and sign in with **email + password**. The email is verified by a link or code before the first project is submitted. **Amended 2026-12-27 (client decision):** the 6-digit email code must be entered before the first sign-in (resend and change email on that screen); unverified sign-ups are deleted after 7 days. Google/Apple count as verified. |
| FR-02 | A client can sign up and sign in with a **Saudi mobile number + one-time password (OTP)** sent by SMS through a Saudi SMS provider chosen by the client (OQ-9). |
| FR-03 | A client can sign up and sign in with **Google** and with **Apple**. |
| FR-04 | One person has one account. Sign-in methods with the same verified email or mobile are linked to that account. With Apple "Hide my email", the account is matched by the Apple ID only. **Amended 2026-12-27:** Google/Apple take over a matching *unverified* email/password sign-up (password removed, other sessions signed out, audited); accounts with only a mobile number are never auto-linked; an email is sent when a method is linked (max 1 Google + 1 Apple). |
| FR-05 | Self sign-up always creates a **Client** account. Signing up with an email or mobile that belongs to a freelancer or admin is refused (BR-01). |
| FR-06 | Freelancer and admin accounts are created by an admin. The person gets an invitation email to set a password. They may also sign in with Google, Apple or mobile OTP if it matches their registered email or mobile. **Amended 2026-12-27:** admins can't sign in with or link Google/Apple; freelancers follow the client rules. |
| FR-07 | Password reset by email link. Mobile OTP needs no password. |
| FR-08 | Admin accounts must use a second factor (OTP by SMS or email). |
| FR-09 | The server loads the user's role(s) at sign-in and checks them on every API call (NFR-02). |
| FR-10 | A client can delete their account from the web and mobile app (required by app stores), after re-authentication. Personal data is anonymized. Projects, history and ratings are kept in anonymized form until the retention period ends (NFR-22). Deletion is refused while a service is IN_PROGRESS, AWAITING_CLIENT, DELIVERED or REVISION. |
| FR-11 | A user chooses the interface language (Arabic / English). It is also used for their emails and push messages. Arabic is the default. |

### 3.2 User management (admin)
| ID | Requirement |
|---|---|
| FR-12 | An admin creates a freelancer with: full name, email, mobile, city / cities covered, short bio, work role(s), and the catalog services they may do. |
| FR-13 | An admin can edit a freelancer's work roles and enabled services, and can deactivate or reactivate them. A freelancer who has active assignments cannot be deactivated until the admin reassigns or cancels those services (BR-22). |
| FR-14 | An admin can create, deactivate and reactivate other admin accounts. |
| FR-15 | An admin can view clients and deactivate or reactivate a client account. |
| FR-16 | Deactivated users cannot sign in. Their data and history stay intact. |
| FR-17 | The freelancer list shows work roles, enabled services, cities, open workload (number of active assignments) and average rating (admin only), with filters on these fields. An admin can resend an invitation. |

### 3.3 Service catalog and lookups
| ID | Requirement |
|---|---|
| FR-18 | The catalog starts with the 16 services in §6. |
| FR-19 | An admin can add and edit a service: code, name (AR/EN), description (AR/EN), type (Design / Implementation), "needs a design first" (Yes / Optional, implementation only), display order. Type and code cannot change once the service has been used. |
| FR-20 | An admin can **stop** (deactivate) and reactivate a service. A stopped service cannot be chosen for new requests. Services already requested continue normally. |
| FR-21 | An admin manages the project lookup lists: property types, design styles, space types and cities, all in AR/EN (initial values in §6.3). |

### 3.4 Projects (client)
| ID | Requirement |
|---|---|
| FR-22 | A client creates a project with all the Chapter 2 fields:<br>a) **Property type** (lookup) and **location**: city (KSA), district, address text, optional map pin (the client chooses the map provider, OQ-9);<br>b) **Dimensions and spaces**: total area (m²), number of floors, list of spaces (space type, count, optional area);<br>c) **Project requirements** (free text);<br>d) **Preferred design styles** (multi-select lookup, plus free text);<br>e) **Expected budget in SAR** (from–to range);<br>f) **Expected completion date** (must be in the future);<br>g) **Reference images and documents** (uploads and links);<br>h) **Required services** (§3.5). "Required products" are free-text notes only, because products and purchasing are out of scope. |
| FR-23 | Mandatory to submit: project title, property type, city, total area, requirements text, at least one service. Everything else is optional. |
| FR-24 | A client can save a project as **Draft**, edit it and submit it later. A draft can be deleted. Never-submitted drafts are purged after an inactivity period set in configuration, with a notice before (NFR-22). |
| FR-25 | Every project gets a unique reference such as `PRJ-2026-000123`, and each of its services a reference such as `PRJ-2026-000123-S02`. |
| FR-26 | After submission, the client can edit project fields and add references until the first service reaches IN_PROGRESS. After that, changes are requested in the chat. |
| FR-27 | The client can add services to a project while it is ACTIVE (OQ-10). Each new service starts its own workflow (status DRAFT, then SUBMITTED / WAITING_FOR_DESIGN when the client confirms). |
| FR-28 | The client sees a project page with every service, its status, freelancer (DA-05), deliverables, history timeline (client view) and chat. |

### 3.5 Project services
| ID | Requirement |
|---|---|
| FR-29 | A project contains one or more services from the active catalog: design only, implementation only, or both. |
| FR-30 | For each implementation service whose "needs a design first" is **Yes**, the client must either (a) link it to a design service in the same project, or (b) **attach their own existing design files** (OQ-2). In case (b) the admin checks the files when assigning. |
| FR-31 | For an implementation service whose "needs a design first" is **Optional**, the client may link it to a design service in the same project, attach their own design, or leave it unlinked. |
| FR-32 | An implementation service is linked to at most one design service. Several implementation services may be linked to the same design service. |
| FR-33 | Each service is tracked separately: status, current freelancer, deliverables, revision counter, history and rating. |
| FR-34 | The client may add a note per service (specific requirements for that service). |

### 3.6 Assignment and acceptance
| ID | Requirement |
|---|---|
| FR-35 | Admins see a queue of services in SUBMITTED, oldest first, with project summary, city and service. |
| FR-36 | An admin assigns a SUBMITTED service to an **eligible** freelancer (BR-04). The service goes to PENDING_ACCEPTANCE and the freelancer is notified. The client is **not** told who was offered (DA-05). |
| FR-37 | The freelancer sees the offer with the project details and reference files (but not the client's contact details, DA-03), and **accepts** or **declines**. A decline needs a reason and returns the service to SUBMITTED for the admin. |
| FR-38 | When assigning, the admin sees for each candidate: work roles, enabled services, cities, open workload, average rating and past declines on this project. |
| FR-39 | An admin can **reassign** a service in any non-final state after assignment, with a reason. The new freelancer must accept (PENDING_ACCEPTANCE). Deliverables and the revision counter are kept (BR-27). |
| FR-40 | A pending offer has no automatic expiry (OQ-8). A reminder goes to the freelancer and the admins after 48 hours, and the admin reassigns manually. |

### 3.7 Work, deliverables and revisions
| ID | Requirement |
|---|---|
| FR-41 | **Questions and replies live on the service page, not in the chat.** The assigned freelancer can **ask the client for information** with a question (one open question per service at a time). The service moves to AWAITING_CLIENT. The client answers on the same service page with a reply (text, optional attachments), which returns the service to the state it came from (T-12). The question and the reply are shown as an "Information requests" list on the service page and in its history. They are not chat messages. |
| FR-42 | The freelancer uploads deliverables (files) and/or adds **links** (e.g. cloud folder, 3D viewer), each with a title and optional note. Deliverables are grouped by delivery round (Delivery 1, 2, …). |
| FR-43 | The freelancer **delivers** a round (at least one file or link). The service goes to DELIVERED and the client is notified. For implementation services, "delivered" means **site hand-over**, and the freelancer may attach hand-over photos and documents. |
| FR-44 | The client reviews a delivery and either **accepts** it (service → COMPLETED) or **requests a revision** with comments (service → REVISION). For implementation, the client accepts the site hand-over in the app. |
| FR-45 | A service allows **3 revision rounds in total** over its life (OQ-3). When the limit is reached the client can only accept, or ask the admin (in the chat) for more rounds. |
| FR-46 | An admin can grant extra revision rounds to a service, with a reason. The grant is logged (AUD-07). |
| FR-47 | Deliverables cannot be deleted after delivery. A freelancer can remove an undelivered draft file. |

### 3.8 Design → implementation hand-over
| ID | Requirement |
|---|---|
| FR-48 | When the project is submitted, an implementation service linked to a design service that is not COMPLETED starts in **WAITING_FOR_DESIGN**. It cannot be assigned. |
| FR-49 | When the client accepts the final design (design service → COMPLETED), the system processes each linked implementation service in WAITING_FOR_DESIGN:<br>a) **Auto hand-over:** if the designer holds the **Implementer** role (and is active and enabled for that implementation service), the system offers the implementation to the same freelancer (PENDING_ACCEPTANCE, marked "hand-over offer").<br>b) Otherwise the service goes to SUBMITTED and the admins are notified to choose an implementer. |
| FR-50 | **Double acceptance:** the freelancer accepts the hand-over offer first. The service then goes to PENDING_CLIENT_APPROVAL and the client is asked to approve this freelancer as implementer. The approval card shows name, short bio and "Designed your project", **no rating** (DA-05, DA-06). When the client approves, the service goes to IN_PROGRESS. |
| FR-51 | If the freelancer declines the hand-over offer, or the client declines the implementer, the service goes to SUBMITTED and the admin chooses the implementer. |
| FR-52 | When several implementation services are linked to the same design, each gets its own hand-over offer and approval. The client may approve them together in one screen. |

### 3.9 Chat
| ID | Requirement |
|---|---|
| FR-53 | Each submitted project has one chat. The participants are the client, the freelancers with access under DA-02, and all admins. All contact between them goes through it (DA-03). Chat is for free conversation. Information requests (FR-41) are **not** sent there. |
| FR-54 | Messages are text plus attachments (images, documents). Each message shows its sender, role and time. Messages cannot be edited or deleted, but an admin can hide an abusive message, and the hiding is logged. The chat does not mask phone numbers or emails in Phase 1 (see Pending client decisions, Q-4). |
| FR-55 | Unread counters per project. New messages trigger notifications (§7, N-19). |
| FR-56 | The chat is near real-time on web and mobile (messages appear within a few seconds without a refresh). |

### 3.10 Notifications
| ID | Requirement |
|---|---|
| FR-57 | The system sends the notifications in §7 through **in-app**, **email** and, for clients with the mobile app, **push**. Push carries no personal data (ids only). |
| FR-58 | In-app notifications have a list, unread counter and mark-as-read, and each one links to the related project or service. |
| FR-59 | A user can turn off email for chat messages and reminders. Workflow notifications cannot be turned off. |
| FR-60 | Notification texts follow the recipient's language (FR-11). |

### 3.11 Ratings and reviews (OQ-5)
| ID | Requirement |
|---|---|
| FR-61 | When a service reaches COMPLETED, the client is asked to rate the freelancer: **1–5 stars** plus an optional comment. There is no client rating by the freelancer in Phase 1. |
| FR-62 | One rating per completed service. It cannot be changed after submission. |
| FR-63 | Ratings and comments are visible to **admins only** (DA-06). The freelancer does not see them. The client sees only their own rating, read-only. The freelancer's average is used by admins in assignment (FR-38) and in the freelancer list (FR-17). No notification about a received rating is sent to the freelancer. |
| FR-64 | An admin can hide a review comment that breaks the platform rules. The star value stays, and the action is logged. |

### 3.12 Tracking, lists and dashboards
| ID | Requirement |
|---|---|
| FR-65 | Every user has a role-filtered list (client: own projects; freelancer: offers and assignments; admin: all) with search and filters by status, service, type, city, freelancer (admin) and dates. |
| FR-66 | Every service page shows a history timeline (§9), newest first. |
| FR-67 | Admin dashboard: services by status, the queue waiting for assignment, pending offers older than 48 h, services on hold, revision-limit cases, clients inactive for more than 3 days, and per-freelancer workload and rating. The admin top bar has a global search over references and client / freelancer names. |
| FR-68 | Freelancer dashboard: pending offers, active work, items awaiting the client, completed work. **No ratings** (DA-06). |

### 3.13 Localization and market
| ID | Requirement |
|---|---|
| FR-69 | The whole UI, emails, push and SMS texts are available in Arabic (RTL) and English (LTR). |
| FR-70 | Amounts are in SAR. Dates are Gregorian only in Phase 1 (Hijri may be added later). Digits are Western (0–9) in both languages. Time zone is Asia/Riyadh. Mobile numbers use the +966 format. |
| FR-71 | Catalog items and lookups have AR and EN names. User-entered text is stored as typed (no translation). The team drafts the Arabic wording (service names, lookups, terms, privacy policy, UI labels) and the client approves it (OQ-11). |
