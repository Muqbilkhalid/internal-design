# User flows and information architecture (Phase 1)

Version 0.1 · 2026-12-17 · UI/UX Designer (for tech-lead-architect, milestone M5, task t1)

| Item | Value |
|---|---|
| Sources | `docs/analysis/srs-v0.2.md`, `open-questions.md` (session 5/6 answers), `models/use-cases.md`, `models/service-state.md`, `models/activity-project-lifecycle.md`, `docs/architecture/architecture.md` §2–§11 |
| Not used | `request-state-draft.md` (obsolete). `srs-v1.0.md` does not exist yet, so v0.2 + the OQ answers are the baseline |
| Covers | UC-01..UC-25 (see §5) |

## Change log
| Version | Date | Change |
|---|---|---|
| 0.1 | 2026-12-17 | First version: IA (sitemap and routes per role, Flutter tabs), 18 flows, UC traceability. |

### Baseline that changes the analysis documents
- **OQ-1..OQ-4 and OQ-6..OQ-11 accepted.** That means no auto-accept, the admin cannot accept for the client, the client can attach their own design for I-01/I-06, revisions are counted as 3 per service in total, contact details are hidden, offers never expire, and the client can cancel only before work starts but can add services while the project is ACTIVE.
- **OQ-5 changed: ratings are for admins only.** The freelancer never sees a star value, a comment or an average. The freelancer dashboard has **no rating** tile. **N-20 "Rating received" goes to admins only**, so the freelancer gets no notification about it (this contradicts SRS §7 N-20, and the SRS needs updating). The client submits the rating and can see what they submitted (read-only).
- **Action buttons come from `allowedActions`.** Every service screen draws its buttons from `GET /services/{id}` → `allowedActions` (architecture §4.1). The flows show the *possible* actions, and the UI never re-implements the transition rules. On 409 `status_changed` the screen shows the banner "This service changed. Refresh" and reloads.

### Conventions used in this document
- Screen IDs: **AU-** auth (web + mobile), **CW-** client web, **CM-** client mobile (Flutter), **FW-** freelancer web, **AW-** admin web, **SH-** shared web screens. Wireframes and final screens reuse these IDs.
- Flow IDs: **FL-01..FL-18**.
- **[ASSUMPTION-UX]** = a design decision of mine that is not in the SRS. It is easy to change.
- Arabic is the primary language. Every screen exists in AR (RTL) and EN (LTR). Routes are language-neutral, and the language is a user setting (FR-11), not part of the URL.

---

## 1. Information architecture overview

```mermaid
flowchart TB
    PUB["Public: /auth/*, /legal/*"] --> ROLE{"Role after sign-in"}
    ROLE -->|Client| CW["Client web /client/*"]
    ROLE -->|Client| CM["Client Flutter app<br/>5 tabs"]
    ROLE -->|Freelancer| FW["Freelancer web /freelancer/*"]
    ROLE -->|"Admin + 2FA"| AW["Admin web /admin/*"]

    CW --> CW1["Home"] & CW2["Projects"] & CW3["Messages"] & CW4["Notifications"] & CW5["Account"]
    FW --> FW1["Home"] & FW2["Offers"] & FW3["My work"] & FW4["Messages"] & FW5["Notifications"] & FW6["Account"]
    AW --> AW1["Dashboard"] & AW2["Queue"] & AW3["Projects & services"] & AW4["Freelancers"] & AW5["Clients"] & AW6["Ratings"] & AW7["Catalog & lookups"] & AW8["Admins"] & AW9["Audit log"] & AW10["Messages"]
```

**Navigation pattern**
- **Web:** a top bar with the logo, global search (admin only), the notifications bell with an unread counter, the messages icon with an unread counter, the language switch AR/EN, and the avatar menu (Account, Sign out). The side navigation sits on the start side, which is the right in AR and the left in EN. Below 768 px the side navigation collapses into a drawer.
- **Mobile (client):** a bottom tab bar with Home, Projects, Messages, Notifications and Account. Flows that create or act on something (the wizard, delivery review, approval, rating) open as full-screen stacks above the tabs.
- **Deep links:** every notification opens the related project or service (FR-58). Web uses the route. The app uses `app://projects/{id}/services/{sid}` and universal links that mirror the web routes.
- **Role guard:** a signed-in user who opens another role's route (for example a client on `/admin/*`) is redirected to their own home. A record the user cannot see shows the **Not found** page (the API returns 404, architecture §3).

---

## 2. Sitemap and routes per role

### 2.1 Auth and public (`/auth/*`, `/legal/*`): web; the same screens are in the app
| Route | ID | Screen | Notes / UCs |
|---|---|---|---|
| `/auth/sign-in` | AU-01 | Sign in: method chooser (email + password form, "Continue with mobile", Google, Apple) | UC-02. One screen for every role |
| `/auth/sign-up` | AU-02 | Create client account: method chooser | UC-01. Clients only (FR-05) |
| `/auth/sign-up/email` | AU-03 | Email sign-up form (name, email, password, language, consent) | UC-01 |
| `/auth/otp` | AU-04 | Enter Saudi mobile (+966 5x) | UC-01/02, BR-23 |
| `/auth/otp/verify` | AU-05 | Enter the 6-digit code, with a 60 s resend timer and attempts left | NFR-04 |
| `/auth/complete-profile` | AU-06 | First-time profile: name, language, terms + privacy consent | First sign-up by OTP, Google or Apple (NFR-13) |
| `/auth/verify-email` | AU-07 | Verify email: code input plus "resend". It is also reached from the link | FR-01 |
| `/auth/mfa` | AU-08 | Admin second factor: choose SMS or email, enter the code | FR-08. Admins only |
| `/auth/forgot-password` | AU-09 | Request a reset link | FR-07 |
| `/auth/reset-password?token=` | AU-10 | Set a new password, including the expired-link state | FR-07 |
| `/auth/invitation?token=` | AU-11 | Freelancer/admin invitation: set a password, with an expired-token state | FR-06 |
| `/legal/terms`, `/legal/privacy` | AU-12 | Terms and privacy policy (AR/EN) | NFR-13 |
| `/403`, `/404`, `/error` | SH-01 | Not allowed, not found, and generic error pages | |

### 2.2 Client web (`/client/*`)
| Route | ID | Screen | UCs |
|---|---|---|---|
| `/client` | CW-01 | **Home**: an "Needs your action" list (AWAITING_CLIENT, DELIVERED, PENDING_CLIENT_APPROVAL, ratings to give), active projects, drafts, and a "New project" button | UC-22 |
| `/client/projects` | CW-02 | **Projects list**: tabs All / Drafts / Active / Completed / Cancelled, search, filters (status, service, type, city, dates) | UC-22, FR-65 |
| `/client/projects/new` | — | Creates a draft (`POST /projects`) and redirects to step 1 | UC-04 |
| `/client/projects/:projectId/wizard/:step` | CW-03 | **Project wizard**, steps: `property` (type, title, city, district, address, map pin) · `spaces` (area, floors, spaces) · `needs` (requirements, styles, products notes) · `budget` (SAR range, expected date) · `references` (uploads + links) · `services` (choose services, note per service, link/attach design) · `review` (summary + submit) | UC-04, UC-05 |
| `/client/projects/:projectId` | CW-04 | **Project page**, Overview tab: status, services with status cards and the "next step" for each, key details | UC-22, FR-28 |
| `/client/projects/:projectId/details` | CW-05 | Project details (read; editable until the first service is IN_PROGRESS, FR-26) | UC-06 |
| `/client/projects/:projectId/references` | CW-06 | Reference files and links (add until locked) | UC-06 |
| `/client/projects/:projectId/chat` | CW-07 | Project chat | UC-17 |
| `/client/projects/:projectId/services/add` | CW-08 | Add services to an ACTIVE project (the services step of the wizard, alone) | UC-06, FR-27 |
| `/client/projects/:projectId/services/:serviceId` | CW-09 | **Service page**: status, freelancer (display name only), what happens next, actions (`allowedActions`), deliveries by round, revision counter "1 of 3 used", timeline (client view, AUD-05) | UC-10, 12, 15, 22, 25 |
| `/client/projects/:projectId/services/:serviceId/deliveries/:round` | CW-10 | **Review delivery**: files, links, the freelancer's note, Accept / Request changes | UC-12 |
| `/client/projects/:projectId/handover` | CW-11 | **Approve implementers (batch)**: every service in PENDING_CLIENT_APPROVAL, approve or decline each, one submit | UC-15, FR-52 |
| `/client/projects/:projectId/services/:serviceId/rate` | CW-12 | **Rate freelancer**: 1–5 stars + comment, once | UC-18 |
| `/client/messages` | CW-13 | Chat inbox: one row per project with an unread counter | UC-17 |
| `/client/notifications` | SH-02 | Notifications list (shared web component) | UC-23 |
| `/client/account` | CW-14 | **Account**: profile, language, sign-in methods (link/unlink), notification preferences, download my data | UC-03 |
| `/client/account/delete` | CW-15 | **Delete account**: explanation, active-work block, confirmation | UC-03, FR-10 |

Dialogs (they have no route, but each gets its own wireframe): **DLG-01** ask-reply (CW-09), **DLG-02** request changes with comments (CW-10), **DLG-03** cancel service with reason and the BR-19 linked list (CW-09), **DLG-04** decline implementer with reason (CW-11), **DLG-05** delete draft, **DLG-06** discard wizard changes.

### 2.3 Client Flutter app (clients only)
| Tab / stack | ID | Screen | Same as web |
|---|---|---|---|
| Launch | CM-00 | Splash, forced-update screen (426 `update_required`), offline banner | — |
| Onboarding | CM-01 | 3 intro slides + language choice (first launch only) [ASSUMPTION-UX] | — |
| Auth stack | AU-01..AU-07 | Same auth screens as web (except AU-08 and AU-11, which are admin/freelancer only) | AU-* |
| **Tab 1 Home** | CM-02 | Needs your action, active projects, "New project" FAB | CW-01 |
| **Tab 2 Projects** | CM-03 | Projects list with segmented filters | CW-02 |
| Projects › wizard | CM-04 | Wizard, one step per screen with a progress bar, the same 7 steps. Uploads come from the camera, the gallery or files | CW-03 |
| Projects › project | CM-05 | Project page with segments Services / Details / References / Chat | CW-04..07 |
| Projects › add services | CM-06 | Add services | CW-08 |
| Projects › service | CM-07 | Service page (status, actions, deliveries, timeline) | CW-09 |
| Projects › delivery | CM-08 | Review delivery (file previewer, open link) | CW-10 |
| Projects › hand-over | CM-09 | Approve implementers (batch) | CW-11 |
| Projects › rate | CM-10 | Rate freelancer (bottom sheet) | CW-12 |
| **Tab 3 Messages** | CM-11 | Chat inbox → CM-12 chat thread | CW-13 / CW-07 |
| **Tab 4 Notifications** | CM-13 | Notifications list | SH-02 |
| **Tab 5 Account** | CM-14 | Profile, language, sign-in methods, notifications (push/email toggles), privacy, sign out | CW-14 |
| Account › delete | CM-15 | Delete account | CW-15 |
| System | CM-16 | Push permission pre-prompt, shown in context after the first project submit (NFR-16) | — |

### 2.4 Freelancer web (`/freelancer/*`)
| Route | ID | Screen | UCs |
|---|---|---|---|
| `/freelancer` | FW-01 | **Home**: pending offers, active work, awaiting client, completed. **No rating tile** (OQ-5) | UC-22, FR-68 |
| `/freelancer/offers` | FW-02 | Offers list (PENDING_ACCEPTANCE), with a "Hand-over offer" badge and the age of each offer | UC-08 |
| `/freelancer/offers/:serviceId` | FW-03 | **Offer detail**: project brief (city + district only, no address and no contacts), references, service note, linked design (hand-over), Accept / Decline | UC-08 |
| `/freelancer/work` | FW-04 | My work: assignments by status (In progress, Awaiting client, Delivered, Revision, On hold, Completed, Past), with filters | UC-22 |
| `/freelancer/work/:serviceId` | FW-05 | **Service workspace**: brief (full address after acceptance), references, the client's info replies, the **draft round** (upload files, add links, remove drafts), Deliver, Ask client, revision comments, previous rounds (including those of earlier freelancers, BR-27), timeline (own view) | UC-09, 11, 22, 25 |
| `/freelancer/projects/:projectId` | FW-06 | Project brief (read-only), listing only my services in this project | UC-22 |
| `/freelancer/projects/:projectId/chat` | FW-07 | Project chat. Read-only once access ends (DA-02) | UC-17 |
| `/freelancer/messages` | FW-08 | Chat inbox | UC-17 |
| `/freelancer/notifications` | SH-02 | Notifications | UC-23 |
| `/freelancer/account` | FW-09 | Profile (name and bio editable [ASSUMPTION-UX]; work roles, enabled services and cities **read-only**, set by the admin), language, sign-in methods, notification preferences. **No delete** (the admin deactivates) | UC-03 |

Dialogs: **DLG-07** decline offer with reason, **DLG-08** ask client (question + attachments), **DLG-09** deliver confirmation (round summary + note).

### 2.5 Admin web (`/admin/*`): every route needs the `amr=mfa` session
| Route | ID | Screen | UCs |
|---|---|---|---|
| `/admin` | AW-01 | **Dashboard**: services by status, queue size, offers > 48 h, on hold, revision-limit cases, clients inactive > 3 days, workload/rating per freelancer | UC-22, FR-67 |
| `/admin/queue` | AW-02 | **Assignment queue**: SUBMITTED, oldest first, with project summary, city and service. The "Assign" button opens AW-05 | UC-07, FR-35 |
| `/admin/projects` | AW-03 | All projects: search and filters | UC-22 |
| `/admin/projects/:projectId` | AW-04 | Project page (admin view): all fields, services, chat tab, full history | UC-22 |
| `/admin/services` | AW-06 | All services: filters by status, type, service, city, freelancer, dates, "needs attention" | UC-22 |
| `/admin/services/:serviceId` | AW-07 | **Service admin page**: status, current freelancer, actions (Assign, Reassign, Hold, Resume, Cancel, Unlink design, Grant extra rounds), deliveries, **full timeline** (status + assignments + declines + reasons) | UC-07, 13, 16, 25 |
| `/admin/services/:serviceId/assign` | AW-05 | **Choose freelancer**: eligible candidates (roles, services, cities, workload, avg rating, past declines on this project), a city warning, and a reason field for reassign | UC-07, FR-38 |
| `/admin/projects/:projectId/chat` | AW-08 | Chat, with "Hide message" (reason) | UC-17 |
| `/admin/messages` | AW-09 | Chat inbox (all projects, unread first) | UC-17 |
| `/admin/freelancers` | AW-10 | Freelancers list: roles, services, cities, workload, avg rating, status, with filters | UC-19, FR-17 |
| `/admin/freelancers/new` | AW-11 | Create freelancer (sends the invitation) | UC-19 |
| `/admin/freelancers/:id` | AW-12 | Freelancer profile: tabs Profile & roles / Enabled services / Assignments / **Ratings** (admins only) / History. Deactivate and reactivate | UC-19, 18 |
| `/admin/ratings` | AW-13 | All ratings: hide comment (reason) | UC-18, FR-64 |
| `/admin/clients`, `/admin/clients/:id` | AW-14 | Clients list and detail (projects, status). Deactivate / reactivate | UC-21 |
| `/admin/admins`, `/admin/admins/new` | AW-15 | Admins list, invite an admin, deactivate | UC-21 |
| `/admin/catalog`, `/admin/catalog/new`, `/admin/catalog/:id` | AW-16 | Service catalog: list, add, edit, stop/reactivate | UC-20 |
| `/admin/lookups/:type` | AW-17 | Lookups: property-types, styles, space-types, cities (AR/EN, order, active) | UC-20 |
| `/admin/audit-log` | AW-18 | Audit log (catalog, users, hides, extra rounds, security events), with filters | UC-25 |
| `/admin/notifications` | SH-02 | Notifications | UC-23 |
| `/admin/account` | AW-19 | Profile, language, 2FA method, sign-in methods | UC-03 |

Dialogs: **DLG-10** reassign reason, **DLG-11** hold reason, **DLG-12** cancel + BR-19 choice, **DLG-13** unlink design reason, **DLG-14** grant extra rounds (number + reason), **DLG-15** hide message/comment reason, **DLG-16** deactivate user (with the BR-22 block).

### 2.6 Status labels and "whose turn" (used on every list and service page)
Labels are a draft. The client reviews the Arabic wording (OQ-11).

| Status | EN | AR | Waiting on | Client sees as an action? |
|---|---|---|---|---|
| WAITING_FOR_DESIGN | Waiting for design | بانتظار اكتمال التصميم | Design service | No |
| SUBMITTED | Finding a professional | جارٍ اختيار المختص | Admin | No |
| PENDING_ACCEPTANCE | Waiting for confirmation | بانتظار تأكيد المختص | Freelancer | No |
| PENDING_CLIENT_APPROVAL | Approve implementer | بانتظار موافقتك على المنفّذ | **Client** | **Yes** |
| IN_PROGRESS | In progress | قيد التنفيذ | Freelancer | No |
| AWAITING_CLIENT | Question for you | بانتظار ردّك | **Client** | **Yes** |
| DELIVERED | Delivered – review | تم التسليم – بانتظار مراجعتك | **Client** | **Yes** |
| REVISION | Being revised | قيد التعديل | Freelancer | No |
| ON_HOLD | On hold | متوقف مؤقتاً | Admin | No |
| COMPLETED | Completed | مكتمل | — (rate if not rated) | Yes, until rated |
| CANCELLED | Cancelled | ملغى | — | No |

The freelancer and admin see the technical name (for example "Pending acceptance"). The client sees the friendlier wording above [ASSUMPTION-UX].

---

## 3. Flows

### FL-01 Client sign-up (4 methods): UC-01
```mermaid
flowchart TD
    S([Client opens AU-02 Create account]) --> M{"Method"}
    M -->|Email| E1["AU-03 name, email, password,<br/>language, accept terms"]
    M -->|Mobile| O1["AU-04 enter +966 5x number"]
    M -->|Google| G1["Google consent popup / sheet"]
    M -->|Apple| A1["Apple sign-in sheet"]

    E1 --> CHK{"Email or mobile used by a<br/>freelancer / admin? BR-01"}
    O1 --> O2{"Saudi mobile format?"}
    O2 -->|No| O1E["Inline error: Saudi numbers only"] --> O1
    O2 -->|Yes| O3["SMS sent → AU-05 enter code<br/>60 s resend, 5 attempts"]
    O3 --> O4{"Code valid?"}
    O4 -->|"Wrong, attempts left"| O3
    O4 -->|"Too many / expired"| O5["Locked: try again later<br/>with countdown"]
    O4 -->|Yes| CHK
    G1 --> CHK
    A1 --> CHK

    CHK -->|Yes| REF["Neutral message:<br/>This account cannot be used here"]
    CHK -->|"Already a client"| LNK["Offer sign-in / link method FR-04<br/>→ signed in"]
    CHK -->|New| NEW{"Profile complete?"}
    NEW -->|"Email method: yes"| CR["Account created"]
    NEW -->|"OTP / Google / Apple: no"| CP["AU-06 name, language,<br/>accept terms + privacy"] --> CR
    CR --> VE{"Email method?"}
    VE -->|Yes| V1["AU-07 verify email code sent<br/>(can skip: needed before submit)"] --> H
    VE -->|No| H([CW-01 / CM-02 Home, empty state:<br/>Create your first project])
```
Error and empty states: the network error has a retry; an expired OTP shows "Send a new code"; a cancelled Google or Apple popup returns to the chooser silently. On iOS, Apple appears above Google (NFR-16).

### FL-02 Sign-in, all roles, including admin 2FA, invitations and password reset: UC-02
```mermaid
flowchart TD
    S([AU-01 Sign in]) --> M{"Method"}
    M -->|"Email + password"| P["Enter email + password"]
    M -->|Mobile OTP| O["AU-04 → AU-05"]
    M -->|Google / Apple| X["Provider sheet"]
    M -->|"Forgot password"| FP["AU-09 email → link sent<br/>(same message if unknown)"] --> RP["AU-10 new password"] --> S

    P --> R{"API result"}
    O --> R
    X --> R
    R -->|"Wrong credentials"| E1["Error, attempts left"] --> S
    R -->|"Locked 15 min / rate limited"| E2["Locked message with time"]
    R -->|Deactivated| E3["Account deactivated:<br/>contact support"]
    R -->|"No account (OTP/Google/Apple)"| SU["Continue as new client → FL-01 AU-06"]
    R -->|"mfaRequired (admin)"| MF["AU-08 choose SMS or email → code"]
    MF -->|Valid| ADM([/admin dashboard])
    MF -->|Invalid| MF
    R -->|"OK client"| CL([/client or app Home])
    R -->|"OK freelancer"| FR([/freelancer])

    INV([Invitation email]) --> I1["AU-11 /auth/invitation?token"]
    I1 -->|"Token expired / used"| I2["Expired: ask the admin<br/>for a new invitation"]
    I1 -->|Valid| I3["Set password"] --> S
```
A deep link opened while signed out returns to the intended route after sign-in.

### FL-03 Create and submit a project (wizard): UC-04, UC-05
```mermaid
flowchart TD
    S([New project on CW-01 / CW-02 / CM-02]) --> D["Draft created PRJ ref"]
    D --> W1["1 Property: title, type, city,<br/>district, address, map pin optional"]
    W1 --> W2["2 Spaces: total m², floors,<br/>spaces list type × count × area"]
    W2 --> W3["3 Needs: requirements text,<br/>styles multi-select + notes, products notes"]
    W3 --> W4["4 Budget SAR from–to,<br/>expected completion date future"]
    W4 --> W5["5 References: upload files ≤100 MB,<br/>add links; scan status per file"]
    W5 --> W6["6 Services: pick from active catalog<br/>Design / Implementation groups"]
    W6 --> IMPL{"Any implementation<br/>service chosen?"}
    IMPL -->|No| W7
    IMPL -->|Yes| ND{"Needs design first?"}
    ND -->|Yes| L1{"Design service in<br/>this project?"}
    L1 -->|Yes| L2["Link to design service<br/>dropdown, default = only design"]
    L1 -->|No| L3["Choose: add a design service<br/>OR attach my own design files"]
    L3 -->|"Add design"| W6
    L3 -->|"Attach files"| L4["Upload design files<br/>required ≥1"]
    ND -->|Optional| L5["Optional: link to a design<br/>or leave unlinked"]
    L2 --> NOTE
    L4 --> NOTE
    L5 --> NOTE
    NOTE["Optional note per service"] --> W7
    W7["7 Review: summary per step with Edit links,<br/>shows which services will wait for design"] --> V{"Valid? FR-23, BR-05, BR-08"}
    V -->|No| VE["Jump to first step with errors,<br/>field messages, data kept"] --> W1
    V -->|Yes| EV{"Email method and<br/>email not verified?"}
    EV -->|Yes| EVB["Block: verify email inline<br/>code + resend"] --> W7
    EV -->|No| SUB["Submit"]
    SUB --> R(["Success: project ACTIVE<br/>each service SUBMITTED or WAITING_FOR_DESIGN<br/>→ CW-04 project page"])
    R --> PU{"Mobile, push not asked yet?"}
    PU -->|Yes| PP["CM-16 push pre-prompt → OS prompt"]

    W1 & W2 & W3 & W4 & W5 & W6 -.->|"Save & exit any time"| DR(["Draft in Projects › Drafts<br/>resume at last step / delete DLG-05"])
```
Notes
- Autosave runs on each step change (`PUT /projects/{id}`). Leaving with unsaved field edits opens DLG-06.
- Mandatory fields are marked on their step: title, property type, city, total area, requirements, and ≥1 service. Everything else is optional.
- On the services step, stopped catalog services are not shown. A service already in the project cannot be chosen again (BR-05).
- An upload that is still `PENDING_SCAN` shows "Checking file…". An `INFECTED` upload is removed with an error. Submit waits until no file is still uploading.

### FL-04 Edit project, add a service, cancel a service (client): UC-06
```mermaid
flowchart TD
    S([CW-04 Project page]) --> A{"Action"}
    A -->|"Edit details / references"| E{"Any service reached<br/>IN_PROGRESS?"}
    E -->|No| E1["CW-05 / CW-06 edit + save"]
    E -->|Yes| E2["Read-only + hint:<br/>Request changes in the chat"] --> CH([FL-11 chat])
    A -->|"Add service"| AD{"Project ACTIVE?"}
    AD -->|"COMPLETED / CANCELLED"| AD1["Hidden; hint: start a new project"]
    AD -->|Yes| AD2["CW-08 services step<br/>same linking rules as FL-03"] --> AD3["Service starts SUBMITTED<br/>or WAITING_FOR_DESIGN"]
    A -->|"Cancel service<br/>(shown only if in allowedActions)"| C1["DLG-03 reason required"]
    C1 --> C2{"Design with linked implementation<br/>services WAITING_FOR_DESIGN?"}
    C2 -->|No| C4
    C2 -->|Yes| C3["Dialog lists linked services:<br/>they will be cancelled too.<br/>Link: Ask the admin to unlink instead → chat"]
    C3 --> C4["Confirm → CANCELLED T-19<br/>project status recalculated"]
```
[ASSUMPTION-UX] BR-19 says only the admin can unlink, so the client's only BR-19 option is "cancel them too". The dialog points to the chat if the client wants to keep the implementation services.

### FL-05 Admin assign and reassign: UC-07
```mermaid
flowchart TD
    S([AW-02 Queue, oldest first]) --> P["Select service → AW-05 Choose freelancer"]
    S2([AW-07 Service page: Reassign]) --> RR["DLG-10 reason required"] --> P
    P --> L["Eligible candidates only BR-04:<br/>roles, enabled services, cities,<br/>workload, avg rating, past declines here"]
    L --> E{"List empty?"}
    E -->|Yes| E1["Empty state: no eligible freelancer<br/>→ link to Freelancers to enable one"]
    E -->|No| C["Select candidate"]
    C --> W{"Project city outside<br/>freelancer coverage?"}
    W -->|Yes| W1["Warning, admin may continue"] --> CF
    W -->|No| CF["Confirm"]
    CF --> R{"API"}
    R -->|"409 status_changed"| RF["Banner: refresh"] --> S
    R -->|"422 not eligible"| P
    R -->|OK| OK(["PENDING_ACCEPTANCE<br/>freelancer notified N-02;<br/>reassign: old freelancer N-18, loses write access"])
```

### FL-06 Freelancer responds to an offer (normal or hand-over): UC-08
```mermaid
flowchart TD
    N([N-02 / N-05 notification or FW-02 Offers]) --> O["FW-03 Offer detail:<br/>brief, city + district, references,<br/>service note; hand-over badge + design link"]
    O --> D{"Decision"}
    D -->|Decline| R["DLG-07 reason required"] --> SB(["Back to SUBMITTED T-05<br/>admins notified N-04;<br/>offer leaves the list"])
    D -->|Accept| H{"Hand-over offer?"}
    H -->|No| IP(["IN_PROGRESS T-04<br/>→ FW-05 workspace, full address shown"])
    H -->|Yes| PCA(["PENDING_CLIENT_APPROVAL T-08<br/>banner: waiting for client approval"])
    PCA --> CA{"Client decision FL-09"}
    CA -->|Approved| IP
    CA -->|Declined| GONE(["Service leaves My work,<br/>notification N-07"])
    O -.->|"No response 48 h"| REM["Reminder N-21 to freelancer + admins<br/>offer stays open"]
```

### FL-07 Ask the client for information and reply: UC-09, UC-10
```mermaid
flowchart TD
    F([FW-05 workspace, IN_PROGRESS or REVISION]) --> Q["DLG-08 Ask client: question required,<br/>attachments optional"]
    Q --> AC(["AWAITING_CLIENT T-11<br/>client notified N-09 IA/EM/PU"])
    AC --> C1([Client: Home 'Question for you' / push])
    C1 --> C2["CW-09 / CM-07 service page:<br/>question card on top"]
    C2 --> C3["DLG-01 Reply: text required,<br/>attachments optional"]
    C3 --> BK(["Back to previous state T-12<br/>freelancer notified N-10"])
    C2 -.->|"3 days no reply"| RM["Reminder N-21"]
    BK --> F
```
Questions and replies also appear as a thread in the service timeline. They are separate from the project chat, because they change the status.

### FL-08 Deliver, review, revision (limit 3) and extra rounds: UC-11, UC-12, UC-13
```mermaid
flowchart TD
    W([FW-05 workspace]) --> U["Draft round N: upload files / add links<br/>title + note each; remove draft items"]
    U --> DV{"Deliver: ≥1 new item? BR-16"}
    DV -->|No| DV1["Deliver disabled + hint"]
    DV -->|Yes| DC["DLG-09 confirm round + note<br/>impl: site hand-over photos/docs"]
    DC --> DL(["DELIVERED T-13 / T-15<br/>round frozen; client N-11"])
    DL --> CR["Client CW-10 / CM-08 review:<br/>files, previews, links, note,<br/>counter: 'Revisions used 1 of 3'"]
    CR --> CD{"Decision"}
    CD -->|Accept| ACC["Confirm: design → 'accept final design'<br/>impl → 'accept site hand-over'"]
    ACC --> CO(["COMPLETED T-16 → FL-12 rating prompt;<br/>design: FL-09 release of linked impl."])
    CD -->|"Request changes"| RL{"Rounds left?"}
    RL -->|Yes| RC["DLG-02 change comments required<br/>impl: snag list"] --> RV(["REVISION T-14, freelancer N-12"]) --> W
    RL -->|No| LIM["Request changes disabled:<br/>'You used all 3 revisions.<br/>Accept or ask the admin in chat'"]
    LIM --> CHAT["Chat FL-11"] --> ADM["Admin AW-07: Grant extra rounds<br/>DLG-14 number + reason"]
    ADM --> GR(["Counter updated, N-14 to client + freelancer"]) --> CR
    CR -.->|"3 days no action"| RM["Reminder N-21, no auto-accept"]
```

### FL-09 Release after design and hand-over double acceptance (with batch approval): UC-14, UC-15
```mermaid
flowchart TD
    D([Design service COMPLETED T-16]) --> LS{"For each linked implementation<br/>service in WAITING_FOR_DESIGN"}
    LS --> EL{"Designer active, holds Implementer,<br/>enabled for this service?"}
    EL -->|No| SUB(["SUBMITTED T-07 → admin queue N-08 → FL-05"])
    EL -->|Yes| OF(["Hand-over offer PENDING_ACCEPTANCE T-06<br/>N-05 to freelancer"])
    OF --> FA{"Freelancer FL-06"}
    FA -->|Declines| SUB
    FA -->|Accepts| PCA(["PENDING_CLIENT_APPROVAL T-08<br/>N-06 client IA/EM/PU"])
    PCA --> CL["Client: Home 'Approve implementer'<br/>→ CW-11 / CM-09 batch screen"]
    CL --> LST["One card per pending service:<br/>freelancer name, the design they delivered,<br/>Approve ✓ / Decline ✗ toggle each"]
    LST --> DEC{"Any declined?"}
    DEC -->|Yes| RS["Reason required per declined card"] --> SEND
    DEC -->|No| SEND["Submit all in one call"]
    SEND --> RES{"Result per service"}
    RES -->|Approved| IP(["IN_PROGRESS T-09, N-07"])
    RES -->|Declined| SUB2(["SUBMITTED T-10 → admin chooses, N-07"])
    RES -->|"409 on one card"| PART["Show which cards failed,<br/>refresh, retry the rest"]
    PCA -.->|"3 days"| RM["Reminder N-21"]
```
With one pending service, the same screen shows one card. The client never sees star ratings (OQ-5): the card shows the name and the completed design only, so the client approves the freelancer they already know from the design.

### FL-10 Admin hold, resume, cancel and unlink (including the BR-19 choice): UC-16
```mermaid
flowchart TD
    S([AW-07 Service admin page; buttons from allowedActions]) --> A{"Action"}
    A -->|Hold| H["DLG-11 reason"] --> H1(["ON_HOLD T-17, N-16"])
    A -->|Resume| R1(["Back to previous state T-18, N-16"])
    A -->|"Unlink design<br/>WAITING_FOR_DESIGN only"| U["DLG-13 reason"] --> U1(["SUBMITTED T-22 → queue"])
    A -->|Cancel| C["DLG-12 reason"]
    C --> L{"Design with linked impl. in<br/>WAITING_FOR_DESIGN?"}
    L -->|No| CC(["CANCELLED T-20, N-17"])
    L -->|Yes| CH["Choose for all linked services:<br/>○ Cancel them too<br/>○ Unlink → send to queue"]
    CH --> CC2(["Design CANCELLED +<br/>linked CANCELLED or SUBMITTED"])
    A -->|"Reassign"| RA([FL-05])
    A -->|"Grant extra rounds"| GE([FL-08])
```
Final states (COMPLETED, CANCELLED) show no action buttons. A note explains that the service is closed and that further work needs a new service or project.

### FL-11 Project chat: UC-17
```mermaid
flowchart TD
    E([Entry: Messages tab / inbox, project Chat tab,<br/>N-19 push or bell]) --> T["Chat thread: messages with sender,<br/>role badge Client / Designer / Implementer / Admin, time"]
    T --> ACC{"Can write? DA-02"}
    ACC -->|"Freelancer reassigned away"| RO["Read-only notice; new messages hidden"]
    ACC -->|Yes| C["Composer: text + attachments<br/>(same file rules)"]
    C --> SND{"Send"}
    SND -->|OK| LIVE["Appears for all within seconds,<br/>unread counters update"]
    SND -->|Fails| RT["Message marked 'Not sent – retry'"]
    T -->|Admin only| HD["Hide message DLG-15 reason<br/>→ 'Message hidden by admin'"]
```
Empty state: "No messages yet. Ask your question here; the admin team can see this chat." Contact details are not shown in profiles, and the chat is the only channel (DA-03).

### FL-12 Rating (client submits, admins see): UC-18
```mermaid
flowchart TD
    C([Service COMPLETED: N-15 or<br/>'Rate your freelancer' card on Home / service page]) --> R["CW-12 / CM-10: 1–5 stars required,<br/>comment optional; 'Only the platform team sees this'"]
    R --> L{"Later?"}
    L -->|"Skip"| K(["Card stays on Home until rated"])
    L -->|Submit| S(["Saved once, read-only 'You rated 4★'<br/>N-20 to admins only"])
    S --> AD["Admin: AW-12 Ratings tab, AW-13 list,<br/>avg rating used in AW-05"]
    AD --> HC["Hide comment DLG-15 reason; stars stay"]
```
The freelancer has no rating screen, tile or notification (OQ-5).

### FL-13 Notifications and reminders: UC-23, UC-24
```mermaid
flowchart TD
    EV([Workflow event / reminder job]) --> CH{"Channels per §7"}
    CH --> IA["In-app: bell counter + SH-02 / CM-13 list"]
    CH --> EM["Email in user's language"]
    CH --> PU["Push (client app only)"]
    IA --> O["Tap item → mark read → deep link<br/>to project / service / chat"]
    PU --> AP{"App state"}
    AP -->|"Signed out"| SI["Sign in → then deep link"]
    AP -->|"Signed in"| O
    O --> NF{"Record still visible?"}
    NF -->|No| NF1["Not found: e.g. offer reassigned"]
    NF -->|Yes| SCR([Target screen with fresh allowedActions])
    IA --> MA["Mark all as read"]
    PREF([Account › Notifications]) --> P1["Toggle email for chat + reminders;<br/>workflow emails locked on; push toggle (app)"]
```

### FL-14 Profile, sign-in methods and account deletion: UC-03
```mermaid
flowchart TD
    S([CW-14 / CM-14 / FW-09 / AW-19 Account]) --> A{"Section"}
    A -->|Profile| P["Name, bio (freelancer); work roles read-only"]
    A -->|Language| LG["AR / EN → UI flips RTL/LTR instantly;<br/>emails + push follow"]
    A -->|"Sign-in methods"| SM["Link Google / Apple / mobile / password;<br/>unlink if another method remains"]
    A -->|"My data"| DX["Download my data PDPL"]
    A -->|"Delete account (client only)"| D1["CW-15 / CM-15: what is deleted and kept"]
    D1 --> D2{"Any service IN_PROGRESS,<br/>AWAITING_CLIENT, DELIVERED, REVISION?"}
    D2 -->|Yes| D3["Blocked: list of those services<br/>with links; ask admin to cancel"]
    D2 -->|No| D4["Re-auth (password / OTP / provider)<br/>+ type confirmation"]
    D4 --> D5(["Anonymized, signed out → goodbye screen"])
```

### FL-15 Admin manages freelancers: UC-19
```mermaid
flowchart TD
    L([AW-10 Freelancers list]) --> N["AW-11 New: name, email, mobile,<br/>cities, bio, work roles ≥1, enabled services"]
    N --> V{"Email / mobile used by a client? BR-01"}
    V -->|Yes| VE["Error on field"]
    V -->|No| INV(["Created, invitation sent N-22<br/>status 'Invited' until password set; Resend invite"])
    L --> P["AW-12 profile"]
    P --> ED["Edit roles / services / cities<br/>services filtered by roles"]
    P --> DA{"Deactivate"}
    DA --> BR{"Active assignments? BR-22"}
    BR -->|Yes| BL["DLG-16 blocked: list services<br/>→ reassign / cancel links"]
    BR -->|No| OK(["Deactivated; can reactivate"])
```

### FL-16 Admin manages the catalog and lookups: UC-20
```mermaid
flowchart TD
    C([AW-16 Catalog list: code, names, type, needs design, active, order]) --> A{"Action"}
    A -->|Add| AD["Form: code unique, name AR/EN,<br/>description AR/EN, type, needs design Yes/Optional (impl.), order"]
    A -->|Edit| ED["Same form; code locked;<br/>type locked once used"]
    A -->|"Stop / Reactivate"| ST["Confirm: 'Hidden from new requests;<br/>existing ones continue'"]
    LK([AW-17 Lookups: tabs property types, styles,<br/>space types, cities]) --> LE["Add / edit AR+EN, order, active"]
```

### FL-17 Admin manages admins and clients: UC-21
```mermaid
flowchart TD
    AA([AW-15 Admins]) --> I["Invite admin: name, email, mobile → invitation → AU-11 → 2FA"]
    AA --> D["Deactivate admin (not self)"]
    CL([AW-14 Clients]) --> CD["Client detail: projects, status"]
    CD --> X{"Deactivate / reactivate"}
    X --> X1(["Client cannot sign in; data kept FR-16"])
```

### FL-18 Track work, the service page and history: UC-22, UC-25
```mermaid
flowchart TD
    H([Role home / dashboard]) --> LST["Role-filtered list: search + filters"]
    LST --> SP["Service page CW-09 / CM-07 / FW-05 / AW-07"]
    SP --> GET["GET service → status, allowedActions, version"]
    GET --> BTN["Render primary action first, secondary in menu;<br/>none → 'Nothing to do now' + who is next"]
    SP --> TL["Timeline: status changes + assignment events<br/>who, role, when, reason"]
    TL --> V{"Viewer"}
    V -->|Client| TC["Status changes + current freelancer;<br/>no other freelancers' declines"]
    V -->|Freelancer| TF["Own assignment events + changes while assigned"]
    V -->|Admin| TA["Everything incl. System actor + trigger"]
    BTN --> ACT["Action → API"]
    ACT -->|"409"| RF["Banner 'This service changed' → reload"]
    ACT -->|"422"| BR["Business message e.g. revision limit"]
    ACT -->|OK| GET
```
Lists have three states: loading (skeleton rows), empty (a message plus the next action, for example "No offers right now"), and error (retry). Dashboards show zero tiles, not blank areas.

---

## 4. Action buttons per status (from `allowedActions`)
For layout only: the server decides what is shown. ★ marks the primary button.

| Status | Client | Freelancer | Admin |
|---|---|---|---|
| WAITING_FOR_DESIGN | Cancel | — | Cancel, Unlink design |
| SUBMITTED | Cancel | — | ★ Assign, Cancel |
| PENDING_ACCEPTANCE | Cancel | ★ Accept, Decline | Reassign, Cancel |
| PENDING_CLIENT_APPROVAL | ★ Approve implementer, Decline, Cancel | — | Reassign, Cancel |
| IN_PROGRESS | — | ★ Deliver, Ask client | Hold, Reassign, Cancel |
| AWAITING_CLIENT | ★ Reply | — | Hold, Reassign, Cancel |
| DELIVERED | ★ Accept, Request changes | — | Hold, Reassign, Cancel, Grant rounds |
| REVISION | — | ★ Re-deliver, Ask client | Hold, Reassign, Cancel, Grant rounds |
| ON_HOLD | — | — | ★ Resume, Reassign, Cancel |
| COMPLETED | ★ Rate (if not rated) | — | — |
| CANCELLED | — | — | — |

---

## 5. Traceability: UC-01..UC-25 → flows and screens
| UC | Name | Flow(s) | Client web | Client mobile | Freelancer web | Admin web |
|---|---|---|---|---|---|---|
| UC-01 | Sign up | FL-01 | AU-02..AU-07, CW-01 | AU-02..AU-07, CM-01, CM-02 | — | — |
| UC-02 | Sign in | FL-02 | AU-01, AU-04, AU-05, AU-09, AU-10 | AU-01, AU-04, AU-05, AU-09 | AU-01, AU-09..AU-11 | AU-01, AU-08, AU-11 |
| UC-03 | Manage profile / delete account | FL-14 | CW-14, CW-15 | CM-14, CM-15 | FW-09 | AW-19 |
| UC-04 | Create and submit project | FL-03 | CW-03, CW-02, CW-04 | CM-04, CM-16 | — | — |
| UC-05 | Choose services and link to design | FL-03 (step 6), FL-04 | CW-03 services step, CW-08 | CM-04, CM-06 | — | — |
| UC-06 | Edit project / add or cancel service | FL-04 | CW-04..CW-06, CW-08, DLG-03 | CM-05, CM-06 | — | — |
| UC-07 | Assign / reassign freelancer | FL-05 | — | — | — | AW-02, AW-05, AW-07, DLG-10 |
| UC-08 | Respond to offer | FL-06 | — | — | FW-02, FW-03, DLG-07 | — |
| UC-09 | Ask client for information | FL-07 | — | — | FW-05, DLG-08 | — |
| UC-10 | Reply to information request | FL-07 | CW-01, CW-09, DLG-01 | CM-02, CM-07 | — | — |
| UC-11 | Deliver work | FL-08 | — | — | FW-05, DLG-09 | — |
| UC-12 | Review delivery | FL-08 | CW-09, CW-10, DLG-02 | CM-07, CM-08 | — | AW-07 (view) |
| UC-13 | Grant extra revision rounds | FL-08, FL-10 | CW-09 (counter) | CM-07 | FW-05 (counter) | AW-07, DLG-14 |
| UC-14 | Release implementation after design (System) | FL-09 | CW-04 (status changes) | CM-05 | FW-02, FW-03 (hand-over offer) | AW-02 (queue), AW-07 |
| UC-15 | Approve hand-over implementer | FL-09 | CW-11, DLG-04 | CM-09 | FW-05 (waiting banner) | AW-07 |
| UC-16 | Hold / resume / cancel service | FL-10 | CW-09 (status, notice) | CM-07 | FW-05 (status, notice) | AW-07, DLG-11..DLG-13 |
| UC-17 | Chat on project | FL-11 | CW-07, CW-13 | CM-11, CM-12 | FW-07, FW-08 | AW-08, AW-09, DLG-15 |
| UC-18 | Rate freelancer | FL-12 | CW-12, CW-01 | CM-10, CM-02 | — (no view, OQ-5) | AW-12, AW-13, DLG-15 |
| UC-19 | Manage freelancers | FL-15 | — | — | — | AW-10..AW-12, DLG-16 |
| UC-20 | Manage catalog and lookups | FL-16 | — | — | — | AW-16, AW-17 |
| UC-21 | Manage admins and clients | FL-17 | — | — | — | AW-14, AW-15 |
| UC-22 | Track projects and dashboards | FL-18 | CW-01, CW-02, CW-04, CW-09 | CM-02, CM-03, CM-05, CM-07 | FW-01, FW-02, FW-04, FW-06 | AW-01, AW-03, AW-04, AW-06, AW-07 |
| UC-23 | Receive notifications | FL-13 | SH-02, CW-14 | CM-13, CM-14, CM-16 | SH-02, FW-09 | SH-02 |
| UC-24 | Send reminders (System) | FL-13, FL-06, FL-07, FL-08, FL-09 | SH-02 | CM-13 | SH-02 | SH-02, AW-01 (offers > 48 h) |
| UC-25 | Record history | FL-18 (timeline) | CW-09 | CM-07 | FW-05 | AW-07, AW-12, AW-18 |

All 25 use cases map to at least one flow and to screens for every role that takes part in them.

---

## 6. Design decisions and open questions for tech-lead-architect

**Decisions (UX, easy to change)**
1. **Client status labels** are friendlier than the technical names (§2.6). Freelancers and admins see the technical names.
2. **Who the client sees during PENDING_ACCEPTANCE:** the client sees "Waiting for confirmation" **without** the freelancer's name until the freelancer accepts. The hand-over case is different, because the client must see the name at PENDING_CLIENT_APPROVAL. → The backend DTO should hide `currentFreelancer` from the client in PENDING_ACCEPTANCE.
3. **Questions and replies** (T-11/T-12) are shown on the service page and in its timeline, not in the project chat.
4. **Wizard:** 7 steps, a server-side draft from step 1, autosave on each step. The email-verification block sits at the submit step and does not stop the client from starting (FR-01).
5. **The client cannot unlink** a design (BR-19). The cancel dialog warns that linked implementation services are cancelled too, and links to the chat.
6. **Mobile has the Messages tab and web has `/client/messages`.** Both are an inbox across projects, while chat stays per project.
7. **Account deletion** asks the user to sign in again before the final confirmation.

**Open questions (assumed answer in brackets; I am not waiting on them)**
- Q-UX-1: Does SRS N-20 ("Rating received" → freelancer) get removed now that OQ-5 makes ratings admin-only? *(Assumed: yes, admins only.)*
- Q-UX-2: May the client see the offered freelancer's name before acceptance? *(Assumed: no, see decision 2.)*
- Q-UX-3: In the hand-over approval, should the client see anything beyond the name and the delivered design, for example a short bio? *(Assumed: name + bio + "Designed your project", with no rating.)*
- Q-UX-4: Do the deep-link route shapes for the Flutter app (`app://projects/{id}/services/{sid}`) suit the mobile developer? Push payloads carry only ids (architecture §7).
- Q-UX-5: Should admin global search cover project and service references plus client and freelancer names? *(Assumed: yes, for references and names.)*
