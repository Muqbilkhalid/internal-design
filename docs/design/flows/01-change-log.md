<!-- Part 1 of 3 of flows.md (design/flows.md). Contents: ../flows.md -->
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

