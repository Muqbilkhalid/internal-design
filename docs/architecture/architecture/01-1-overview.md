<!-- Part 1 of 2 of architecture.md (architecture/architecture.md). Contents: ../architecture.md -->
## 1. Overview

One ASP.NET Core Web API (a **modular monolith**) serves the React web app (all roles) and the Flutter client app.
All business rules, status transitions and authorization live in the API. PostgreSQL is the system of record.
Files go to S3-compatible object storage. Everything is hosted in a Saudi cloud region.

```mermaid
flowchart LR
    subgraph Clients
        WEB["Web app<br/>React + TS + Vite<br/>(client, freelancer, admin)"]
        MOB["Flutter app<br/>(client only)<br/>Android + iOS"]
    end

    subgraph KSA["Saudi cloud region"]
        LB["Load balancer / WAF<br/>TLS 1.2+"]
        subgraph API["ASP.NET Core API (2+ instances)"]
            REST["REST /api/v1<br/>(OpenAPI)"]
            HUB["SignalR hub /hubs/realtime<br/>(chat, notifications)"]
            MOD["Modules: Identity, Users, Catalog,<br/>Projects, Workflow, Assignments,<br/>Deliverables, Chat, Ratings,<br/>Notifications, Audit"]
        end
        WRK["Worker (same codebase)<br/>outbox dispatcher, reminders,<br/>malware scan, retention jobs"]
        PG[("PostgreSQL 17<br/>managed, HA, PITR")]
        RDS[("Redis<br/>SignalR backplane,<br/>rate limits, OTP counters")]
        OBJ[("Object storage<br/>S3-compatible<br/>private buckets")]
        AV["ClamAV<br/>(scanner)"]
    end

    subgraph External["External services"]
        SMS["Saudi SMS provider<br/>(client's choice)"]
        EML["Email provider<br/>(client's choice)"]
        FCM["Firebase Cloud Messaging<br/>(+ APNs)"]
        GGL["Google Sign-In"]
        APL["Sign in with Apple"]
        MAP["Maps (optional pin)"]
    end

    WEB -->|HTTPS + JWT| LB
    MOB -->|HTTPS + JWT| LB
    WEB <-->|WSS| LB
    MOB <-->|WSS| LB
    LB --> REST
    LB --> HUB
    REST --> MOD
    HUB --> MOD
    MOD --> PG
    MOD --> RDS
    MOD -->|presigned URLs| OBJ
    WEB -. "PUT / GET via presigned URL" .-> OBJ
    MOB -. "PUT / GET via presigned URL" .-> OBJ
    WRK --> PG
    WRK --> OBJ
    WRK --> AV
    WRK --> SMS
    WRK --> EML
    WRK --> FCM
    MOD -->|verify ID tokens| GGL
    MOD -->|verify ID tokens| APL
    WEB -.-> MAP
    MOB -.-> MAP
```

### 1.1 Components
| Component | Responsibility | Notes |
|---|---|---|
| Web app | All screens for client, freelancer and admin. Route-guarded by role, but **guards are UX only**; the API decides | React Router routes: `/client/*`, `/freelancer/*`, `/admin/*`, `/auth/*` |
| Flutter app | Client screens only. Push notifications. Sign in with Apple on iOS | A freelancer/admin token is refused by the app (API returns role; app shows "use the web") |
| API | REST + SignalR. Authentication, authorization, workflow, validation, history | Stateless; JWT. 2+ instances behind the load balancer |
| Worker | Background processing: notification outbox, reminders (N-21), email digest for chat (N-19), malware scan, retention/anonymization | Same solution, separate process (`Platform.Worker`). Hangfire on PostgreSQL storage |
| PostgreSQL | System of record, including append-only history and the outbox | Managed service, HA, PITR |
| Redis | SignalR backplane (multi-instance), rate-limit counters, OTP attempt counters | Not a system of record; can be flushed |
| Object storage | Reference files, deliverables, chat attachments | Private buckets, presigned URLs only (NFR-05) |

### 1.2 Backend module boundaries (modular monolith)
Each module owns its tables and exposes application services; modules talk through interfaces and domain events
in-process, not through each other's tables. This lets us split later (organizations, marketplace) without a rewrite.

| Module | Owns |
|---|---|
| Identity | users, credentials, external logins, OTP, refresh tokens, role grants, security events |
| Users | freelancer profiles, work roles, enabled services, cities, admin and client management |
| Catalog | catalog services, lookups (property types, styles, space types, cities) |
| Projects | projects, spaces, styles, references, project services (data), linking design ↔ implementation |
| Workflow | the service state machine, status history, project status derivation |
| Assignments | offers, assignment history, eligibility (BR-04), hand-over (BR-10/11) |
| Deliverables | delivery rounds, deliverable files/links, revision counter |
| Chat | conversations, messages, read markers, hidden messages |
| Ratings | ratings, hidden comments |
| Notifications | in-app notifications, user preferences, outbox, templates (AR/EN) |
| Files | file metadata, upload sessions, scan status, presigned URLs |
| Audit | admin/config change log (AUD-06/07), security log (AUD-08) |

---

## 2. Authentication (FR-01..FR-09, NFR-03, NFR-04, NFR-16)

**Approach:** ASP.NET Core Identity (user store, PBKDF2 password hashing, lockout) with our own token endpoint that
issues JWTs. No third-party identity server is needed for Phase 1.

| Method | Flow |
|---|---|
| Email + password | `POST /auth/register/email` → verification email (6-digit code + link). `POST /auth/login/email`. Unverified email can sign in but cannot submit a project (FR-01) |
| Mobile + OTP | `POST /auth/otp/request` (+9665xxxxxxxx only, BR-23) → SMS via Saudi provider → `POST /auth/otp/verify`. Creates the client on first use |
| Google | The app gets a Google **ID token** (web: Google Identity Services; Flutter: `google_sign_in`) → `POST /auth/external/google`. The API validates signature, audience and issuer |
| Apple | Same with the Apple identity token → `POST /auth/external/apple`. "Hide my email" accounts are matched by Apple `sub` only (FR-04) |

- **Tokens:** access token JWT, 15 min, signed with an asymmetric key (RS256/ES256) kept in the cloud KMS / secret
  manager. Refresh token: opaque, 30 days, **rotated on every use**, stored hashed; reuse of a rotated token revokes the
  whole family. Web stores the refresh token in an `HttpOnly; Secure; SameSite=Strict` cookie; Flutter stores it in
  `flutter_secure_storage`.
- **Claims:** `sub` (user id), `roles` (Client | Freelancer | Admin), `lang`, `amr` (auth methods, incl. `mfa`).
  Work roles and enabled services are **not** in the token: they change, so they are read from the database per request
  (cached for 60 s).
- **Account linking (FR-04):** one user, many `external_logins` + optional password + optional verified mobile. A new
  method with the same **verified** email or mobile is linked to the existing account.
- **BR-01:** sign-up checks email and mobile against freelancer/admin accounts and refuses with a neutral message.
- **Freelancer/admin invitations (FR-06):** single-use invitation token (48 h) → set password. They may also link Google,
  Apple or OTP if it matches their registered email or mobile.
- **Admin second factor (FR-08):** after password/external sign-in, admins must pass an OTP (SMS or email) before a
  token with `amr=mfa` is issued. Admin endpoints require `amr=mfa`.
- **OTP rules (NFR-04):** 6 digits, 5 min TTL, 5 attempts, 60 s resend gap, daily caps per number (10) and per IP (30),
  stored hashed; counters in Redis, issuance logged in PostgreSQL (AUD-08).
- **Lockout and rate limits:** Identity lockout after 5 failed passwords (15 min). ASP.NET Core rate limiter on `/auth/*`
  (per IP + per identifier). CAPTCHA hook ready on OTP request if abuse is seen.
- **Account deletion (FR-10):** `DELETE /me` → refused if any service is IN_PROGRESS, AWAITING_CLIENT, DELIVERED or
  REVISION; otherwise personal fields are anonymized, logins and tokens removed, projects/history kept anonymized.

## 3. Authorization (NFR-02, §2.3, DA-01..DA-04, BR-17, BR-18)

Three layers, all on the server:

1. **Role policies** on every endpoint: `[Authorize(Policy = "Client" | "Freelancer" | "Admin" | "AdminMfa")]`.
   A global fallback policy requires an authenticated user, so a missing attribute never means "public".
   Public endpoints are explicitly `[AllowAnonymous]` (auth, health, public catalog/lookups).
2. **Record-level checks** through one service, `IAccessPolicy`, used by every query and command:
   - `CanViewProject(user, projectId)`: owner client, **or** freelancer with a pending offer or current assignment on a
     service of that project (DA-02), **or** admin.
   - `CanActOnService(user, serviceId)`: owner client, or the **current** offered/assigned freelancer, or admin.
   - Queries apply the same rule as a filter (`projects.Where(AccessFilter(user))`) so lists never leak rows.
   - Past freelancers (after reassignment) get read-only access to their own deliverables and history only (DA-02);
     the previous freelancer loses write access at once (BR-18).
3. **Field-level shaping (DTOs per audience):** freelancers never receive client email/mobile (DA-03, OQ-4); the
   site address is included only after the implementer has accepted (OQ-4 answer). Ratings are returned **only to
   admins** (OQ-5): no rating or average in any freelancer response, and N-20 goes to admins only. The client's history
   timeline hides other freelancers' declines and reasons (AUD-05), and the client does not see the offered
   freelancer's name while a normal offer is PENDING_ACCEPTANCE (shown again from IN_PROGRESS, and at hand-over
   approval).

A denied record check returns **404** (not 403) for records the user may not know exist, and 403 for known records
with a forbidden action. Every endpoint has an authorization integration test (see coding standards).

## 4. Workflow enforcement (§4, BR-13, NFR-12, NFR-18, AUD-01..AUD-03)

### 4.1 One table-driven state machine
All transitions T-01..T-22 are declared in **one** place, `Workflow/ServiceTransitions.cs`:

```csharp
// illustrative, not production code
Define(T.T14, from: [Delivered], to: Revision, actor: Actor.ClientOwner,
       reason: Required, guard: RevisionsLeft, effects: [IncrementRevisions, Notify(N12)]);
Define(T.T16, from: [Delivered], to: Completed, actor: Actor.ClientOwner,
       effects: [ReleaseLinkedImplementations /*T-06/T-07*/, RequestRating, Notify(N15)]);
Define(T.T21, from: [PendingAcceptance, PendingClientApproval, InProgress, AwaitingClient,
                     Delivered, Revision, OnHold], to: PendingAcceptance, actor: Actor.Admin,
       reason: Required, guard: NewFreelancerEligible, effects: [WriteAssignment(Reassign), Notify(N18)]);
```

- **One entry point:** `IWorkflowService.ExecuteAsync(serviceId, transitionId, actor, input, expectedVersion)`.
  No other code writes `project_services.status` (enforced by code review + an architecture test that scans for
  assignments to `Status` outside the Workflow module).
- **Checks, in order:** transition exists → current status ∈ `from` → actor matches (role + ownership / current
  assignment) → reason present when required → guard (e.g. BR-12 rounds left, BR-16 ≥1 new deliverable, BR-04
  eligibility, BR-09 design completed) → apply.
- **Return-to-previous states** (T-12, T-18): the service stores `awaiting_return_status` when entering
  AWAITING_CLIENT and `resume_status` when entering ON_HOLD (two columns, because AWAITING_CLIENT → ON_HOLD → resume →
  reply must still return to the right state; see `erd-review.md` ER-1).
- **Services of a draft project** have status `DRAFT` (not an SRS state): no history row; submit runs T-01/T-02 with
  `from_status = NULL`.
- **In one database transaction:** update the service (status, version), insert `service_status_history`, insert
  `assignment_history` when applicable, run synchronous effects (T-16 → T-06/T-07 on linked services, project status
  recalculation BR-24), insert outbox rows for notifications. Commit. The worker then sends notifications (NFR-17:
  a failed notification never rolls back the transition).
- **Concurrency (NFR-18):** optimistic, using PostgreSQL `xmin` as the EF Core concurrency token on `project_services`.
  Clients send the `version` they saw (`If-Match` header / body field). A conflict returns **409** with
  `code = "status_changed"`, and the UI refreshes.
- **System actor:** T-06/T-07 and reminders run with `Actor.System` and record the trigger (AUD-03).
- **Allowed actions to clients:** `GET /services/{id}` returns `allowedActions: ["accept","requestRevision",...]`
  computed by the same table for the current user. Web and mobile render buttons from this list and never re-implement
  the rules.
- **Tests:** a generated test matrix covers every (status × transition × actor) combination: allowed ones succeed,
  every other one is rejected.

### 4.2 Project status
Derived (§4.4) by the Workflow module after every service transition, in the same transaction. Users cannot set it.

### 4.3 Hand-over (§4.3, BR-10, BR-11)
On T-16 for a design service, for each linked implementation service in WAITING_FOR_DESIGN: if the designer is active,
holds Implementer and is enabled for that catalog service → T-06 (offer with `is_handover_offer = true`); else T-07. Accepting
a hand-over offer runs T-08 (→ PENDING_CLIENT_APPROVAL); the client then runs T-09 or T-10. Several linked services can be
approved together through a batch endpoint that executes T-09 per service in one transaction (FR-52).

## 5. Files (FR-22g, FR-42, FR-47, FR-54, NFR-05, NFR-14)

- **Upload flow:** `POST /files/upload-sessions` (purpose, name, size, content type) → API validates type/size
  (≤ 100 MB, allow-list per NFR-05) and access → returns a **presigned PUT URL** (10 min) → client uploads directly to
  storage → `POST /files/{id}/complete` → file is `PENDING_SCAN` → worker scans with ClamAV → `CLEAN` (usable) or
  `INFECTED` (deleted, uploader notified). Only CLEAN files can be attached to a delivery or shown to others.
- **Download:** `GET /files/{id}/url` checks access, returns a presigned GET URL valid for 5 minutes.
- **Buckets:** one private bucket per environment, keys `projects/{projectId}/{purpose}/{fileId}`. Server-side
  encryption. No public access. Versioning on; lifecycle removes unattached uploads after 24 h.
- **Links** (cloud folders, 3D viewers) are stored as URLs with title; validated as https.
- Bigger than 100 MB: shared as links (OQ-6 answer).

## 6. Chat and real time (FR-53..FR-56, NFR-06)

- One conversation per submitted project. Messages stored in PostgreSQL (source of truth).
- `POST /projects/{id}/messages` persists, then pushes over **SignalR** to group `project:{id}`; members are computed with
  the same `CanViewProject` rule at join time and re-checked on reassignment (DA-02).
- SignalR runs on WebSockets with fallback; Redis backplane for multiple API instances. Flutter uses the
  `signalr_netcore` client; when the app is in background, push (FCM) is used instead.
- Read markers per user per conversation give unread counters. Messages are immutable; admins can hide (logged, AUD-07).
- Contact details (phone, email) typed in chat are **not** filtered in Phase 1 (assumption, see §12 Q-4).

## 7. Notifications (§7, FR-57..FR-60, NFR-17)

- Workflow and other modules write **outbox** rows in the same transaction as the business change.
- The worker expands each event into recipients × channels (§7 table, stored as configuration in code), renders the
  template in the recipient's language, and sends:
  - **In-app:** row in `notifications` + SignalR push to `user:{id}`.
  - **Email:** through the email provider (abstracted behind `IEmailSender`).
  - **Push:** FCM HTTP v1 (iOS through APNs via FCM). Device tokens per user/device. **Push payloads carry no personal
    data**: only a title key, the service reference and an id; the app fetches details over the API (residency, §8).
  - **SMS:** OTP only (and N-22), through `ISmsSender` (Saudi provider).
- Retries with exponential back-off (5 attempts), then dead-letter + alert. Idempotency key per (event, recipient,
  channel).
- Reminders (N-21: offer > 48 h; client inactive 3 days) and the chat email digest (N-19: unread > 30 min) are Hangfire
  recurring jobs (every 15 min) with "already reminded" markers.
- Preferences: users can turn off email for chat and reminders; workflow notifications cannot be turned off (FR-59).

## 8. Hosting and data residency (NFR-08, NFR-14, OQ-6)

- **All data at rest** (database, backups, object storage, logs) in a **Saudi cloud region**. Data kept 5 years.
- **Recommended:** a hyperscaler region in KSA that offers managed PostgreSQL, S3-compatible storage, Kubernetes or
  container apps, Redis and a KMS. Current candidates: **Google Cloud `me-central2` (Dammam)**, Oracle Cloud (Jeddah /
  Riyadh), Alibaba Cloud / STC Cloud (Riyadh), and the Microsoft Azure / AWS Saudi regions as they become generally
  available. Final choice: **[DECISION NEEDED] Q-1**. The design uses only portable building blocks (containers,
  PostgreSQL, S3 API, Redis) so it does not lock in a vendor.
- **Environments:** dev, staging, production; separate projects/accounts, separate databases and buckets, separate keys.
- **Runtime:** containers (Docker). API ×2+ and worker ×1+ on managed Kubernetes or a managed container service; managed
  PostgreSQL with HA standby; managed Redis.
- **Availability 99.5%:** 2+ API instances across zones, HA database, health checks (`/health/live`, `/health/ready`),
  zero-downtime rolling deploys, migrations that are backward compatible (expand → migrate → contract).
- **Backups (NFR-08):** managed daily backups kept 30 days + PITR (7 days minimum); object storage versioning; monthly
  restore test (DBA). Retention for 5 years is about **business data**, not backups.
- **Cross-border data:** Google/Apple sign-in, FCM/APNs and possibly the email provider are outside KSA. We minimise
  what is sent (no personal data in push payloads; email only the necessary text). Whether this is acceptable under
  PDPL is **[DECISION NEEDED] Q-2**.

## 9. Localization (FR-69..FR-71, NFR-10)

- **API:** stores UTC (`timestamptz`); returns ISO-8601 UTC. Catalog and lookups have `name_ar` / `name_en`; the API
  returns both (clients pick by UI language) so cached data does not depend on the request language. Error messages are
  returned as **codes** + a message in the `Accept-Language` language. Notification templates exist in AR and EN.
- **Web:** `i18next` with AR and EN resource files; `<html dir="rtl" lang="ar">` switch; CSS uses **logical
  properties** only (`margin-inline-start`, Tailwind `ms-*`/`me-*`); icons that imply direction are mirrored; dates via
  `Intl.DateTimeFormat` with `timeZone: "Asia/Riyadh"` and optional Hijri (`islamic-umalqura` calendar); SAR via
  `Intl.NumberFormat`.
- **Flutter:** `flutter_localizations` + ARB files (`intl`), `Directionality` from locale, `EdgeInsetsDirectional` only,
  Arabic font with Latin fallback.
- **Mobile numbers:** stored E.164 (`+9665XXXXXXXX`).

## 10. Cross-cutting

- **API style:** REST, JSON, `/api/v1/...` (NFR-20); OpenAPI 3 document generated from code is the contract; TS client
  for web and Dart client for Flutter are generated from it. A minimum supported app version header
  (`X-App-Version`) lets the API return **426** with `code = "update_required"` after a forced-update date.
- **Errors:** RFC 9457 Problem Details (§11.3).
- **Validation:** FluentValidation on every command; database constraints as the last line.
- **Logging/observability (NFR-19):** Serilog JSON logs with correlation id (`X-Correlation-Id`, W3C trace context),
  OpenTelemetry traces/metrics, error tracking (Sentry, self-hosted or EU/KSA region per Q-2), health checks, alerts on
  5xx rate, p95 latency, outbox backlog and dead letters. No personal data or tokens in logs.
- **Security:** HTTPS only + HSTS; CORS allow-list per environment; security headers (CSP on web); secrets only in the
  cloud secret manager (never in code or repo); dependency and container scanning in CI; database access only through
  EF Core (parameterised); least-privilege DB roles (§10.1).
- **Privacy (NFR-13):** consent record at sign-up (terms + privacy version, time); `GET /me/data-export` for the right of
  access (JSON); deletion per FR-10; 5-year retention job anonymizes personal data of closed accounts after the period.

### 10.1 Append-only history (AUD-04, NFR-21)
- `service_status_history`, `assignment_history`, `audit_log`, `security_events` are insert-only.
- Enforced **in the database**: the application role gets `INSERT, SELECT` only on these tables (no `UPDATE`,
  `DELETE`, `TRUNCATE`), plus a `BEFORE UPDATE OR DELETE` trigger that raises an error (protects even against owner
  mistakes). Migrations run with a separate migration role.
- Anonymization on account deletion does **not** rewrite history rows: history references `user_id`; the user row is
  anonymized, so history shows "Deleted user".

---

