# Database design (ERD): Interior Design & Fit-out Platform, Phase 1

| Item | Value |
|---|---|
| Version | **1.1** (DBA findings DBA-1..DBA-21 and Tech Lead ER-1..ER-17 applied) |
| Date | 2026-12-17 |
| Reviews | `docs/architecture/erd-review.md` (Tech Lead), `docs/database/dba-review.md` (DBA, resolutions in its §7) |
| Author | Backend Developer (for tech-lead-architect) |
| Target | PostgreSQL 17, EF Core 10 + Npgsql, ASP.NET Core Identity |
| Requirements baseline | `docs/analysis/srs-v0.2.md` + `open-questions.md` "Client answers" (all suggested answers accepted, **OQ-5: ratings visible to admins only**). `srs-v1.0.md` does not exist yet: re-check this document when it is issued |
| Architecture | `docs/architecture/architecture.md` v1.0 (§2 auth, §3 authorization, §4 workflow, §5 files, §7 outbox, §10.1 append-only, §11 API) |
| Status | Design only. No migrations or production code in this phase |

Because the client accepted the suggested answers, the SRS **[ASSUMPTION]** labels behind OQ-1..OQ-11 are treated
as confirmed. Design choices made by the backend developer that the Tech Lead or DBA should confirm are marked
**[TL?]** and are listed in §6.

## Change log

### v1.1 (2026-12-17): DBA review and Tech Lead ERD review applied
| Ref | Change | Where |
|---|---|---|
| ER-4 / DBA-18 | `uq_project_services__project_catalog` is now a **partial** unique index `WHERE status <> 'CANCELLED'`: a cancelled service can be requested again; code enforces BR-05 as written in the SRS | §2.4 `project_services`, §6 P-4 |
| ER-1..ER-17 | P-1..P-16 decisions recorded; §6 has a Status column | §6 |
| DBA-1 | Retention exception in **every** protection trigger: role `platform_retention` + session flag `app.retention_purge` + minimum row age read from the new config table `retention_policies` (no periods hard-coded in triggers). New project purge procedure with a fixed delete order. Ratings are purged with their project (TL decision) | §2.13, §3.1, §3.6 |
| DBA-2 | New roles/ownership script: admin bootstrap (roles, schemas `app` + `hangfire` owned by `platform_owner`, `ALTER ROLE platform_migrator SET role`), default privileges for tables **and sequences**, Hangfire schema installed by the migration step (`PrepareSchemaIfNecessary = false`), CI ownership check | §0, §3.1 |
| DBA-3 | 13 FK indexes added (draft delete, purge, refresh-token self FK, devices); `ix_refresh_tokens__user_active` replaced by full `ix_refresh_tokens__user` | §2.1, §2.4–§2.11 |
| DBA-4 | Outbox lease: `locked_until` dropped; `next_attempt_at` is the lease expiry; `PROCESSING` included in the due index and the poll. Same pattern on `notification_dispatches` (new status `SENDING`) | §2.11, §3.7 |
| DBA-5 | Database created `UTF8` + UTF-8 `LC_CTYPE`; `app.normalize_search()` (Arabic letter forms, tashkeel, tatweel); generated columns `projects.title_search`, `users.full_name_search` with trigram indexes; lookup `uq_<table>__name_ar` on the normalized name | §2.1, §2.3, §2.4, §3.8 |
| DBA-6 | Composite FKs guarantee the denormalized `project_id` / `project_service_id` copies; supporting uniques `(id, project_id)`, `(id, project_service_id)`, `(id, project_service_id, freelancer_id)`; `current_assignment_id` checked together with `current_freelancer_id` | §2.4–§2.10, §3.9 |
| DBA-7 | `project_services.last_client_reminder_at` moved to new table `service_reminders` (no `xmin` bump from the reminder job). `users.last_sign_in_at` kept (accepted, reason in dba-review §7) | §2.4, §2.5 |
| DBA-8 | `seq bigint GENERATED ALWAYS AS IDENTITY` on `service_status_history`, `assignment_history`, `audit_log`; timelines ordered by `seq` | §2.5, §2.6, §2.12 |
| DBA-9 | Dropped: `ix_project_services__project`, `ix_service_assignments__freelancer_project_open`, `ix_users__status`, `ix_projects__reference_trgm`; `ix_files__sha256` made partial; `..._freelancer_project_all` gets `INCLUDE (state)` | §2.1, §2.4, §2.6, §2.8 |
| DBA-10 | Purge time indexes: BRIN on `notifications.created_at` and `security_events.occurred_at`; btree on `otp_requests.created_at`, `user_action_tokens.expires_at`; batched purges | §2.1, §2.11, §3.6 |
| DBA-11 | `trg_deliverables_frozen` also on INSERT; BR-01/BR-03 triggers lock the parent row first (no write skew) | §2.1, §2.2, §2.7 |
| DBA-12 | `security_events` 24 months, `otp_requests` 30 days (configuration, pending client / PDPL counsel) | §2.13, §3.6 |
| DBA-13 | `notifications.params` holds ids only; names resolved at read time | §2.11 |
| DBA-14 | Retention rules for tokens, devices, DEAD outbox, drafts (12 months inactive + 30-day notice, new table `draft_purge_notices`), files of deleted drafts (`files.delete_requested_at`), Hangfire | §2.4, §2.8, §3.6 |
| DBA-15 | Positive-value CHECKs; outbox `event_code` regex fixed; `uq_role_grants__active` uses `NULLS NOT DISTINCT` | several tables |
| DBA-16 | Per-role timeouts and connection limits; `platform_readonly` sees contact data only through masked views | §3.1 |
| DBA-17 | fillfactor / autovacuum settings for hot and queue tables | §3.1 |
| DBA-19 | Audit FK columns not indexed: exception written into §0 | §0 |
| DBA-20 / DBA-21 | No partitioning in Phase 1; index validation plan in the build phase (noted) | §6 |

### v0.9 (2026-12-17)
First complete design for Tech Lead + DBA review.

---

## 0. Conventions

| Topic | Rule |
|---|---|
| Database | Created once per environment by the provider's admin user: `ENCODING 'UTF8'`, `LC_COLLATE`/`LC_CTYPE` `'en_US.UTF-8'` (or the PG 17 builtin `C.UTF-8` provider), never `C`/`POSIX` (DBA-5: `pg_trgm` would ignore Arabic letters). Acceptance test: `SELECT show_trgm('مجلس رجال')` is not `{}`. See §3.1. |
| Schema | All application tables in schema `app`. Hangfire uses its own schema `hangfire`. Both schemas are created by the admin bootstrap and owned by `platform_owner`; the Hangfire tables are installed/upgraded by the migration step running as `platform_migrator`, and API/Worker run with `PrepareSchemaIfNecessary = false` (DBA-2, §3.1). |
| Naming | `snake_case` tables (plural) and columns. Constraints: `pk_<table>`, `fk_<table>__<column>`, `uq_<table>__<cols>`, `ck_<table>__<rule>`, `ix_<table>__<cols>`. EF Core: `UseSnakeCaseNamingConvention()` (EFCore.NamingConventions) **[TL?: confirm a build for EF Core 10, otherwise explicit `ToTable/HasColumnName`]**. |
| Primary keys | `uuid`, **UUIDv7 generated in the app** (`Guid.CreateVersion7()`), `ValueGeneratedNever()`. Npgsql writes `Guid` in RFC byte order, so v7 ids are time-ordered in btree indexes. Exceptions: pure link tables (composite PK) and the ASP.NET Identity login table (composite PK required by Identity). |
| Human references | Separate unique columns (`projects.reference`, `project_services.reference`), see §3.3. |
| Time | `timestamptz` everywhere, stored and returned in UTC. `date` only for `projects.expected_completion_date` (a calendar date). Display in Asia/Riyadh is a client concern. |
| Enums | `text` + `CHECK (col IN (...))`, values in UPPER_SNAKE_CASE. EF Core: `HasConversion<string>()` + `HasCheckConstraint`. Adding a value = one migration that replaces the CHECK. |
| Money | `numeric(14,2)` in SAR. No currency column in Phase 1 (SAR only, FR-70). |
| Text | `varchar(n)` where a limit is part of the rule (names, titles, codes); `text` + `CHECK (char_length(...) <= n)` for long free text. All user text stored as typed (FR-71). |
| Mobile numbers | E.164, `CHECK (mobile_e164 ~ '^\+[1-9][0-9]{7,14}$')`; Saudi-only for OTP (BR-23) is checked in code. |
| Audit columns **[A]** | Every mutable table has `created_at timestamptz NOT NULL DEFAULT now()`, `created_by uuid NULL` → `users(id)`, `updated_at timestamptz NOT NULL DEFAULT now()`, `updated_by uuid NULL` → `users(id)` (`ON DELETE RESTRICT`). `NULL` by = self sign-up or System. Set by an EF Core `SaveChanges` interceptor. Tables marked **[A]** below have these four columns; they are not repeated. |
| Concurrency | `xmin` as concurrency token (`uint Version { get; set; }` + `.IsRowVersion()`), returned to clients as `version`. Mandatory on `project_services`; also on `projects`, `catalog_services`, `users`, `freelancer_profiles` (admin/client edit conflicts). |
| Deletes | Users are **never** hard-deleted (anonymized, §3.4). Default FK action is `ON DELETE RESTRICT`. `CASCADE` only for owned child rows of a draft project and for link tables. Closed projects are removed only by the retention purge (§3.6), which deletes children explicitly in a fixed order, so RESTRICT stays. |
| FK indexes | PostgreSQL does not index FK columns automatically: every FK column on the referencing side of a table whose parent rows are deleted (draft delete, retention purge, token/device/outbox purge) or used in a join has an index (listed per table). **Exception (DBA-19):** audit FK columns that point to `users` (`created_by`, `updated_by`, `granted_by`, `revoked_by`, `status_changed_by`, `offered_by`, `hidden_by`, `answered_by`, `reviewed_by`, `delivered_by`, …) are intentionally **not** indexed: users are never deleted, so no FK check runs from that side. |
| Composite FKs | Denormalized copies of a parent key (`project_id`, `project_service_id`) are guaranteed by composite FKs to a `(id, <copy>)` unique on the parent (DBA-6, §3.9). |
| Extensions | `pg_trgm` (Arabic/English search, FR-65; confirmed as a mandatory provider feature in dba-review §6). No `uuid-ossp`/`pgcrypto` needed (ids and hashes made in the app). |
| Retention | Retention periods are **configuration** in `app.retention_policies` (§2.13), read by the purge jobs and by the protection triggers. No period is hard-coded in a trigger or in code (§3.6). |

### 0.1 Module ownership (architecture §1.2)
| Module | Tables |
|---|---|
| Identity | `users`, `user_claims`*, `user_tokens`*, `external_logins`, `role_grants`, `organizations`, `memberships`, `refresh_tokens`, `otp_requests`, `user_action_tokens`, `user_devices`, `consents`, `security_events` |
| Users | `freelancer_profiles`, `freelancer_work_roles`, `freelancer_services`, `freelancer_cities` |
| Catalog | `catalog_services`, `property_types`, `design_styles`, `space_types`, `cities` |
| Projects | `projects`, `project_spaces`, `project_styles`, `project_references`, `project_services`, `reference_counters`, `draft_purge_notices` |
| Workflow | `service_status_history`, `service_info_requests`, `info_request_attachments`, `service_reminders` |
| Assignments | `service_assignments`, `assignment_history` |
| Deliverables | `delivery_rounds`, `deliverables` |
| Files | `files` |
| Chat | `conversations`, `chat_messages`, `chat_message_attachments`, `chat_read_markers` |
| Ratings | `ratings` |
| Notifications | `outbox_messages`, `notification_dispatches`, `notifications`, `notification_preferences` |
| Audit | `audit_log`, `retention_policies` |

\* framework tables of ASP.NET Core Identity, unused in Phase 1 (§2.1).

**Append-only (DB-enforced, §3.1):** `service_status_history`, `assignment_history`, `audit_log`, `security_events`.
**Immutable with a guarded exception (trigger, §3.1):** `chat_messages` (only hide columns), `ratings` (only
comment-hide columns), `deliverables` (frozen once their round is delivered).
**Retention exception (DBA-1, §3.6):** every one of these triggers allows DELETE only for a member of
`platform_retention`, with `app.retention_purge = 'on'` set by the purge procedure, and only for rows older than the
period configured in `retention_policies`.

---

## 1. ER diagrams

Attributes shown are the keys and the most important columns; §2 has the full spec.

### 1.1 Identity, roles, organizations (reserved) and freelancers

```mermaid
erDiagram
    users ||--|{ role_grants : "holds"
    organizations |o--o{ role_grants : "scopes (later)"
    organizations ||--o{ memberships : "has (later)"
    users ||--o{ memberships : "belongs to (later)"
    users ||--o{ external_logins : "signs in with"
    users ||--o{ refresh_tokens : "owns"
    users |o--o{ otp_requests : "requests"
    users ||--o{ user_action_tokens : "verify / reset / invite"
    users ||--o{ user_devices : "push tokens"
    users ||--o{ consents : "accepted"
    users |o--o{ security_events : "subject of"
    users ||--o| freelancer_profiles : "is freelancer"
    freelancer_profiles ||--|{ freelancer_work_roles : "has 1..2"
    freelancer_profiles ||--o{ freelancer_services : "enabled for"
    freelancer_profiles ||--o{ freelancer_cities : "covers"
    catalog_services ||--o{ freelancer_services : "enabled"
    cities ||--o{ freelancer_cities : "covered"

    users {
        uuid id PK
        varchar full_name
        text full_name_search "generated, normalized (v1.1)"
        varchar email "nullable"
        varchar normalized_email UK "partial unique"
        bool email_confirmed
        varchar mobile_e164 UK "partial unique"
        bool mobile_confirmed
        varchar password_hash "Identity PBKDF2"
        text preferred_language "AR|EN"
        text status "ACTIVE|DEACTIVATED|DELETED"
        bool two_factor_enabled
        timestamptz anonymized_at
    }
    role_grants {
        uuid id PK
        uuid user_id FK
        text role "CLIENT|FREELANCER|ADMIN"
        uuid organization_id FK "null in Phase 1"
        timestamptz revoked_at
    }
    organizations {
        uuid id PK
        varchar name_ar
        varchar name_en
        text status
    }
    memberships {
        uuid id PK
        uuid organization_id FK
        uuid user_id FK
        text status
    }
    external_logins {
        varchar login_provider PK "GOOGLE|APPLE"
        varchar provider_key PK "sub"
        uuid user_id FK
        varchar provider_email
    }
    refresh_tokens {
        uuid id PK
        uuid user_id FK
        uuid family_id
        bytea token_hash UK
        timestamptz expires_at
        timestamptz revoked_at
        uuid replaced_by_id FK
    }
    otp_requests {
        uuid id PK
        uuid user_id FK "nullable"
        text purpose "SIGN_IN|MFA|VERIFY_MOBILE"
        text channel "SMS|EMAIL"
        varchar destination
        bytea code_hash
        smallint attempts
        timestamptz expires_at
        timestamptz consumed_at
    }
    user_action_tokens {
        uuid id PK
        uuid user_id FK
        text purpose "EMAIL_VERIFICATION|PASSWORD_RESET|INVITATION"
        bytea token_hash UK
        timestamptz expires_at
        timestamptz consumed_at
    }
    user_devices {
        uuid id PK
        uuid user_id FK
        text platform "ANDROID|IOS"
        varchar push_token UK
    }
    consents {
        uuid id PK
        uuid user_id FK
        text document_type "TERMS|PRIVACY"
        varchar document_version
        timestamptz accepted_at
    }
    security_events {
        uuid id PK "append-only"
        uuid user_id FK
        text event_type
        text outcome
        bytea identifier_hash
        timestamptz occurred_at
    }
    freelancer_profiles {
        uuid user_id PK, FK
        text bio
    }
    freelancer_work_roles {
        uuid freelancer_id PK, FK
        text work_role PK "DESIGNER|IMPLEMENTER"
    }
    freelancer_services {
        uuid freelancer_id PK, FK
        uuid catalog_service_id PK, FK
    }
    freelancer_cities {
        uuid freelancer_id PK, FK
        uuid city_id PK, FK
    }
    catalog_services {
        uuid id PK
        varchar code UK
    }
    cities {
        uuid id PK
        varchar code UK
    }
```

### 1.2 Catalog, projects, services, workflow and assignments

```mermaid
erDiagram
    users ||--o{ projects : "client owns"
    property_types ||--o{ projects : "type"
    cities ||--o{ projects : "located in"
    projects ||--o{ project_spaces : "has"
    space_types ||--o{ project_spaces : "type"
    projects ||--o{ project_styles : "prefers"
    design_styles ||--o{ project_styles : "style"
    projects ||--o{ project_references : "references"
    project_services |o--o{ project_references : "client design files (FR-30b)"
    files |o--o{ project_references : "file"
    projects ||--|{ project_services : "requests 1..n"
    catalog_services ||--o{ project_services : "of type"
    project_services |o--o{ project_services : "impl linked to design"
    users |o--o{ project_services : "current freelancer"
    project_services ||--o{ service_status_history : "status changes"
    project_services ||--o{ service_assignments : "offers / assignments"
    service_assignments ||--|{ assignment_history : "events"
    users ||--o{ service_assignments : "freelancer"
    project_services ||--o{ service_info_requests : "questions"
    service_info_requests ||--o{ info_request_attachments : "reply files"
    project_services ||--o{ service_reminders : "reminder markers (v1.1)"
    projects ||--o| draft_purge_notices : "draft purge notice (v1.1)"
    projects ||--o{ service_assignments : "project_id copy (composite FK)"
    projects ||--o{ service_status_history : "project_id copy (composite FK)"

    catalog_services {
        uuid id PK
        varchar code UK "D-01, I-01 (immutable)"
        varchar name_ar
        varchar name_en
        text service_type "DESIGN|IMPLEMENTATION"
        text design_requirement "NONE|REQUIRED|OPTIONAL"
        bool is_active
        int display_order
    }
    property_types {
        uuid id PK
        varchar code UK
        varchar name_ar
        varchar name_en
        bool is_active
    }
    design_styles {
        uuid id PK
        varchar code UK
    }
    space_types {
        uuid id PK
        varchar code UK
    }
    cities {
        uuid id PK
        varchar code UK
    }
    projects {
        uuid id PK
        varchar reference UK "PRJ-2026-000123"
        uuid client_id FK
        varchar title
        text title_search "generated, normalized (v1.1)"
        text status "DRAFT|ACTIVE|COMPLETED|CANCELLED"
        uuid property_type_id FK
        uuid city_id FK
        numeric total_area_m2
        numeric budget_from_sar
        numeric budget_to_sar
        date expected_completion_date
        smallint last_service_no
        timestamptz submitted_at
        timestamptz work_started_at
        timestamptz closed_at "retention anchor"
    }
    draft_purge_notices {
        uuid project_id PK, FK
        timestamptz notified_at
        timestamptz purge_after
    }
    service_reminders {
        uuid project_service_id PK, FK
        text kind PK "CLIENT_RESPONSE"
        timestamptz last_sent_at
    }
    project_spaces {
        uuid id PK
        uuid project_id FK
        uuid space_type_id FK
        smallint count
        numeric area_m2
    }
    project_styles {
        uuid project_id PK, FK
        uuid design_style_id PK, FK
    }
    project_references {
        uuid id PK
        uuid project_id FK
        uuid project_service_id FK "CLIENT_DESIGN only"
        text purpose "GENERAL|CLIENT_DESIGN"
        text kind "FILE|LINK"
        uuid file_id FK
        varchar url
    }
    project_services {
        uuid id PK
        varchar reference UK "PRJ-2026-000123-S02"
        uuid project_id FK
        smallint service_no
        uuid catalog_service_id FK
        text service_type "snapshot"
        text status
        text resume_status "ON_HOLD return"
        text awaiting_return_status "AWAITING_CLIENT return"
        smallint revisions_used
        smallint revisions_allowed
        uuid current_freelancer_id FK
        uuid current_assignment_id FK "composite (id, service, freelancer)"
        uuid linked_design_service_id FK "self"
        bool is_handover_offer
        xid xmin "concurrency"
    }
    service_status_history {
        uuid id PK "append-only"
        bigint seq UK "identity, timeline order (v1.1)"
        uuid project_service_id FK "composite with project_id"
        uuid project_id FK
        text transition_code "T-01..T-22"
        text from_status
        text to_status
        text actor_type "USER|SYSTEM"
        uuid actor_user_id FK
        text actor_role
        text reason
        timestamptz occurred_at
    }
    service_assignments {
        uuid id PK
        uuid project_service_id FK "composite with project_id"
        uuid project_id FK
        uuid freelancer_id FK
        text assignment_type "ADMIN_ASSIGNMENT|HANDOVER_OFFER|REASSIGNMENT"
        text state "OFFERED|AWAITING_CLIENT_APPROVAL|ACTIVE|COMPLETED|DECLINED|CLIENT_DECLINED|WITHDRAWN"
        timestamptz offered_at
        timestamptz responded_at
    }
    assignment_history {
        uuid id PK "append-only"
        bigint seq UK "identity (v1.1)"
        uuid assignment_id FK "composite with project_service_id"
        uuid project_service_id FK "composite with project_id"
        uuid project_id FK
        text event_type
        uuid from_freelancer_id FK
        uuid to_freelancer_id FK
        uuid actor_user_id FK
        text reason
        timestamptz occurred_at
    }
    service_info_requests {
        uuid id PK
        uuid project_service_id FK
        text question
        text answer
        text status "OPEN|ANSWERED|CLOSED"
    }
    info_request_attachments {
        uuid info_request_id PK, FK
        uuid file_id PK, FK
    }
    files {
        uuid id PK
    }
    users {
        uuid id PK
    }
```

### 1.3 Deliverables, files, chat and ratings

```mermaid
erDiagram
    project_services ||--o{ delivery_rounds : "rounds 1..n"
    delivery_rounds ||--o{ deliverables : "contains"
    files |o--o{ deliverables : "file"
    projects ||--o| conversations : "one chat"
    conversations ||--o{ chat_messages : "messages"
    chat_messages ||--o{ chat_message_attachments : "attachments"
    files ||--o{ chat_message_attachments : "file"
    conversations ||--o{ chat_read_markers : "read state"
    users ||--o{ chat_read_markers : "reader"
    users ||--o{ chat_messages : "sender"
    users ||--o{ files : "uploads"
    projects |o--o{ files : "belongs to"
    project_services ||--o| ratings : "rated once"
    users ||--o{ ratings : "freelancer rated"

    delivery_rounds {
        uuid id PK
        uuid project_service_id FK
        smallint round_no "UK per service"
        text status "DRAFT|DELIVERED|ACCEPTED|REVISION_REQUESTED"
        uuid freelancer_id FK
        timestamptz delivered_at
        text revision_comment
        smallint revision_no
    }
    deliverables {
        uuid id PK
        uuid delivery_round_id FK "composite with project_service_id"
        uuid project_service_id FK
        text kind "FILE|LINK"
        uuid file_id FK
        varchar url
        varchar title
    }
    files {
        uuid id PK
        varchar storage_key UK
        varchar original_name
        varchar content_type
        bigint size_bytes
        bytea sha256
        text purpose
        text scan_status "PENDING_SCAN|CLEAN|INFECTED"
        uuid uploaded_by FK
        uuid project_id FK
        timestamptz delete_requested_at "v1.1"
    }
    conversations {
        uuid id PK
        uuid project_id FK, UK
        bigint last_message_seq
    }
    chat_messages {
        uuid id PK
        uuid conversation_id FK
        bigint seq "UK per conversation"
        uuid sender_user_id FK
        text sender_role
        text body
        bool is_hidden
        uuid hidden_by FK
        text hidden_reason
    }
    chat_message_attachments {
        uuid message_id PK, FK
        uuid file_id PK, FK
    }
    chat_read_markers {
        uuid conversation_id PK, FK
        uuid user_id PK, FK
        bigint last_read_seq
        bigint digest_notified_seq
    }
    ratings {
        uuid id PK
        uuid project_service_id FK, UK "composite with project_id"
        uuid project_id FK
        uuid freelancer_id FK
        uuid client_id FK
        smallint stars "1..5"
        text comment
        bool comment_hidden
    }
    projects {
        uuid id PK
    }
    project_services {
        uuid id PK
    }
    users {
        uuid id PK
    }
```

### 1.4 Notifications, outbox and audit

```mermaid
erDiagram
    outbox_messages ||--o{ notification_dispatches : "expanded into"
    users ||--o{ notification_dispatches : "recipient"
    users ||--o{ notifications : "in-app inbox"
    users ||--o{ notification_preferences : "opt-outs"
    projects |o--o{ notifications : "links to"
    project_services |o--o{ notifications : "links to"
    users |o--o{ audit_log : "actor"
    projects |o--o{ audit_log : "project rows"

    outbox_messages {
        uuid id PK
        text event_code "N-01..N-22 or internal"
        text aggregate_type
        uuid aggregate_id
        jsonb payload
        text status "PENDING|PROCESSING|PROCESSED|FAILED|DEAD"
        smallint attempts
        timestamptz next_attempt_at "due time and lease expiry"
    }
    notification_dispatches {
        uuid id PK
        uuid outbox_message_id FK
        uuid recipient_user_id FK
        text channel "IN_APP|EMAIL|PUSH|SMS"
        varchar idempotency_key UK
        text status "PENDING|SENDING|SENT|FAILED|DEAD|SKIPPED"
        smallint attempts
        timestamptz next_attempt_at "due time and lease expiry"
    }
    notifications {
        uuid id PK
        uuid user_id FK
        text event_code
        varchar template_key
        jsonb params "ids only (v1.1)"
        uuid project_id FK
        uuid project_service_id FK
        timestamptz read_at
    }
    notification_preferences {
        uuid user_id PK, FK
        text category PK "CHAT_MESSAGES|REMINDERS"
        text channel PK "EMAIL"
        bool enabled
    }
    audit_log {
        uuid id PK "append-only"
        bigint seq UK "identity (v1.1)"
        uuid project_id FK "nullable"
        text actor_type
        uuid actor_user_id FK
        text action
        text entity_type
        uuid entity_id
        text reason
        jsonb old_values
        jsonb new_values
        timestamptz occurred_at
    }
    retention_policies {
        varchar policy_key PK "PROJECT_CLOSED, SECURITY_EVENTS, ..."
        interval retain_for
        text applies_to
    }
    users {
        uuid id PK
    }
    projects {
        uuid id PK
    }
    project_services {
        uuid id PK
    }
```

`retention_policies` has no FK: it is configuration read by the purge jobs and the protection triggers (§2.13, §3.6).

---

## 2. Table-by-table specification

Column format: **name** · type · null · default · notes. "NN" = NOT NULL. **[A]** = the four audit columns (§0).

### 2.1 Identity

#### `users` [A] · xmin
ASP.NET Core Identity user (`AppUser : IdentityUser<Guid>`), mapped to `users`. Roles are **not** Identity roles: the
context derives from `IdentityUserContext<AppUser, Guid, IdentityUserClaim<Guid>, AppExternalLogin,
IdentityUserToken<Guid>>` (no `AspNetRoles`/`AspNetUserRoles`); roles come from `role_grants` through a custom
`IUserClaimsPrincipalFactory`.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app v7 | PK |
| user_name | varchar(256) | NN | | Identity requires it. Set to `id` as text (sign-in is never by user name) |
| normalized_user_name | varchar(256) | NN | | Identity, unique |
| full_name | varchar(200) | NN | | "Deleted user" after anonymization |
| email | varchar(256) | null | | Null for mobile-only clients and after anonymization |
| normalized_email | varchar(256) | null | | Identity upper-invariant |
| email_confirmed | boolean | NN | false | FR-01 |
| mobile_e164 | varchar(16) | null | | Identity `PhoneNumber` mapped here. E.164 CHECK |
| mobile_confirmed | boolean | NN | false | Identity `PhoneNumberConfirmed` |
| password_hash | text | null | | Identity PBKDF2 hash. Null = no password (OTP/Google/Apple only, or invited not yet set) |
| security_stamp | text | null | | Identity; changed on password change / deactivate → invalidates tokens |
| concurrency_stamp | text | null | | Identity (ignored; `xmin` is our token) |
| two_factor_enabled | boolean | NN | false | Forced `true` for admins (FR-08) |
| lockout_enabled | boolean | NN | true | Identity |
| lockout_end | timestamptz | null | | Identity lockout (NFR-03) |
| access_failed_count | integer | NN | 0 | Identity |
| preferred_language | text | NN | 'AR' | `CHECK IN ('AR','EN')` (FR-11, FR-60) |
| status | text | NN | 'ACTIVE' | `CHECK IN ('ACTIVE','DEACTIVATED','DELETED')` (FR-10, FR-13..FR-16) |
| status_changed_at | timestamptz | null | | |
| status_changed_by | uuid | null | | FK users |
| status_reason | text | null | | ≤ 500 |
| invited_at | timestamptz | null | | Freelancer/admin invitation sent (FR-06) |
| last_sign_in_at | timestamptz | null | | Kept here (DBA-7 accepted): the 5-year inactivity rule (§3.6) needs it beyond the 24-month `security_events` window. A rare admin-edit 409 caused by a concurrent sign-in is accepted |
| anonymized_at | timestamptz | null | | Set by FR-10 deletion (§3.4) |
| full_name_search | text | NN | generated | `GENERATED ALWAYS AS (app.normalize_search(full_name)) STORED` (DBA-5, §3.8) |

- PK `pk_users (id)`.
- `uq_users__normalized_user_name (normalized_user_name)`.
- `uq_users__normalized_email (normalized_email) WHERE normalized_email IS NOT NULL`: one account per email (FR-04, BR-01).
- `uq_users__mobile_e164 (mobile_e164) WHERE mobile_e164 IS NOT NULL`: one account per mobile (FR-04, BR-01).
- `ck_users__mobile_format`: `mobile_e164 IS NULL OR mobile_e164 ~ '^\+[1-9][0-9]{7,14}$'`.
- `ck_users__deleted_anonymized`: `(status = 'DELETED') = (anonymized_at IS NOT NULL)`.
- `ck_users__deleted_no_contact`: `status <> 'DELETED' OR (email IS NULL AND mobile_e164 IS NULL AND password_hash IS NULL)`.
- ~~`ix_users__status`~~ dropped in v1.1 (DBA-9: 3 values; lists filter by role first via `ix_role_grants__role`).
- `ix_users__full_name_search_trgm` GIN (`full_name_search gin_trgm_ops`): admin search by name, Arabic-normalized (DBA-5).

Because email and mobile are unique across **all** users, a client can never sign up with an email or mobile of a
freelancer/admin (BR-01, FR-05): the insert fails, and the API returns `identity_in_use` with a neutral message.

#### `user_claims`, `user_tokens` (framework, unused)
Identity's `IdentityUserClaim<Guid>` and `IdentityUserToken<Guid>` mapped to `user_claims (id serial PK, user_id FK
CASCADE, claim_type, claim_value)` and `user_tokens (user_id, login_provider, name, value; PK on all three but value)`.
Phase 1 writes nothing to them (our tokens are in `user_action_tokens`/`refresh_tokens`, claims come from
`role_grants`). Kept to stay on the supported Identity store. **[TL?]**

#### `external_logins`
Identity `IdentityUserLogin<Guid>` subclass `AppExternalLogin` (FR-03, FR-04).

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| login_provider | varchar(32) | NN | | `CHECK IN ('GOOGLE','APPLE')` |
| provider_key | varchar(256) | NN | | Google/Apple `sub` |
| provider_display_name | varchar(64) | null | | Identity |
| user_id | uuid | NN | | FK users `ON DELETE CASCADE` (only reached by anonymization, which deletes rows explicitly) |
| provider_email | varchar(256) | null | | Email in the ID token (may be an Apple relay address). Nulled on anonymization |
| provider_email_verified | boolean | NN | false | Linking only on verified email (FR-04) |
| created_at | timestamptz | NN | now() | |
| last_used_at | timestamptz | null | | |

- PK `(login_provider, provider_key)` (Identity). Apple "Hide my email" is matched by this key only (FR-04).
- `ix_external_logins__user_id (user_id)`: list/unlink a user's logins.

#### `role_grants` [A]
Identity separated from roles (NFR-15). One row per role the user holds; organization-scoped grants later.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | NN | | FK users RESTRICT |
| role | text | NN | | `CHECK IN ('CLIENT','FREELANCER','ADMIN')`. Later roles (CONSULTANT, CONTRACTOR, SUPPLIER, ...) extend the CHECK |
| organization_id | uuid | null | | FK organizations RESTRICT. Always NULL in Phase 1 (platform-level role) |
| granted_at | timestamptz | NN | now() | |
| granted_by | uuid | null | | FK users. Null = self sign-up / deployment bootstrap |
| revoked_at | timestamptz | null | | Grants are revoked, not deleted |
| revoked_by | uuid | null | | FK users |

- `uq_role_grants__active`: `CREATE UNIQUE INDEX ... ON app.role_grants (user_id, role, organization_id) NULLS NOT DISTINCT
  WHERE revoked_at IS NULL` (no duplicate active grant; PG 15+, Npgsql `.AreNullsDistinct(false)`; DBA-15).
- `ck_role_grants__revoked`: `revoked_by IS NULL OR revoked_at IS NOT NULL` (a revoker implies a revoke time; `revoked_by` may stay NULL when the System revokes).
- `ix_role_grants__user_id (user_id) WHERE revoked_at IS NULL`: claims at sign-in (FR-09).
- `ix_role_grants__role (role) WHERE revoked_at IS NULL`: "all admins" for notifications (N-01 etc.).
- **BR-01 exclusivity:** constraint trigger `trg_role_grants_client_exclusive` (`AFTER INSERT OR UPDATE`, deferrable
  initially deferred): raises if the user would hold an active `CLIENT` grant together with any other active platform
  grant. Also checked in code (Identity module). Kept by ER-11. **Write skew (DBA-11):** the trigger function starts
  with `PERFORM 1 FROM app.users WHERE id = NEW.user_id FOR UPDATE;`, so concurrent grant changes for one user are
  serialized under READ COMMITTED.

#### `organizations` [A] (reserved, NFR-15)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| name_ar | varchar(200) | NN | | |
| name_en | varchar(200) | NN | | |
| commercial_registration_no | varchar(20) | null | | CR number (KSA), later phases |
| status | text | NN | 'ACTIVE' | `CHECK IN ('ACTIVE','SUSPENDED','CLOSED')` |

- `uq_organizations__cr (commercial_registration_no) WHERE commercial_registration_no IS NOT NULL`.
- No rows in Phase 1. Business activities, branches and departments are later tables hanging off this one.

#### `memberships` [A] (reserved, NFR-15)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| organization_id | uuid | NN | | FK organizations RESTRICT |
| user_id | uuid | NN | | FK users RESTRICT |
| status | text | NN | 'ACTIVE' | `CHECK IN ('INVITED','ACTIVE','LEFT','REMOVED')` |
| joined_at | timestamptz | null | | |
| left_at | timestamptz | null | | |

- `uq_memberships__org_user (organization_id, user_id)`; `ix_memberships__user_id (user_id)`.
- Org-scoped roles use `role_grants.organization_id`; a user can belong to several organizations (SRS §1.2).

#### `refresh_tokens`
Opaque refresh token, stored hashed, rotated on every use; reuse of a rotated token revokes the family (architecture §2).

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | NN | | FK users CASCADE |
| family_id | uuid | NN | | Same for all rotations of one sign-in |
| token_hash | bytea | NN | | SHA-256 of the token (32 bytes) |
| client_type | text | NN | | `CHECK IN ('WEB','MOBILE')` |
| device_id | uuid | null | | FK user_devices SET NULL |
| auth_methods | text[] | NN | '{}' | `amr` values carried into the next access token (incl. `mfa`) |
| created_at | timestamptz | NN | now() | |
| expires_at | timestamptz | NN | | created + 30 days |
| revoked_at | timestamptz | null | | |
| revoked_reason | text | null | | `CHECK IN ('ROTATED','LOGOUT','REUSE_DETECTED','PASSWORD_CHANGED','DEACTIVATED','ACCOUNT_DELETED','ADMIN')` |
| replaced_by_id | uuid | null | | FK refresh_tokens SET NULL |
| created_ip | inet | null | | |

- `uq_refresh_tokens__token_hash (token_hash)`: lookup on `/auth/refresh`.
- `ix_refresh_tokens__family_id (family_id)`: revoke the whole family on reuse.
- `ix_refresh_tokens__user (user_id)` (full, v1.1 replaces the partial `..._user_active`; DBA-3): revoke all on
  deactivate/password change (FR-16) and delete **all** of a user's tokens on anonymization.
- `ix_refresh_tokens__replaced_by (replaced_by_id) WHERE replaced_by_id IS NOT NULL` (DBA-3): self-FK SET NULL on purge.
- `ix_refresh_tokens__device (device_id) WHERE device_id IS NOT NULL` (DBA-3): FK SET NULL on device delete.
- `ix_refresh_tokens__expires_at (expires_at)`: purge job (expired + `REFRESH_TOKENS` period).
- Storage: `autovacuum_vacuum_scale_factor = 0.05` (DBA-17, high churn).
- `ck_refresh_tokens__hash_len`: `octet_length(token_hash) = 32`.

#### `otp_requests`
Issued OTPs (NFR-04). Counters for rate limits live in Redis; this table is the durable record and the daily-cap
fallback.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | null | | FK users SET NULL. Null when the mobile is not registered yet (sign-up by OTP) |
| purpose | text | NN | | `CHECK IN ('SIGN_IN','MFA','VERIFY_MOBILE')` |
| channel | text | NN | | `CHECK IN ('SMS','EMAIL')` (email only for admin MFA) |
| destination | varchar(256) | NN | | E.164 mobile or email |
| code_hash | bytea | NN | | HMAC-SHA-256(code, server pepper) |
| attempts | smallint | NN | 0 | `CHECK (attempts BETWEEN 0 AND max_attempts)` |
| max_attempts | smallint | NN | 5 | |
| expires_at | timestamptz | NN | | created + 5 min |
| consumed_at | timestamptz | null | | |
| requested_ip | inet | null | | |
| provider_message_id | varchar(128) | null | | SMS provider id |
| created_at | timestamptz | NN | now() | |

- `ix_otp_requests__destination_created (destination, created_at DESC)`: latest valid code, 60 s resend gap, daily cap per number.
- `ix_otp_requests__ip_created (requested_ip, created_at DESC)`: daily cap per IP.
- `ix_otp_requests__created (created_at)` (DBA-10): purge.
- Retention: rows deleted after the `OTP_REQUESTS` period, **30 days** (v1.1, DBA-12; was 90). The daily cap needs
  24 h; issuance is also in `security_events` (AUD-08).

#### `user_action_tokens`
Single-use, hashed tokens for email verification (FR-01), password reset (FR-07) and invitations (FR-06, 48 h).

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | NN | | FK users CASCADE |
| purpose | text | NN | | `CHECK IN ('EMAIL_VERIFICATION','PASSWORD_RESET','INVITATION')` |
| token_hash | bytea | NN | | SHA-256 of link token; the 6-digit email code is hashed into `code_hash` |
| code_hash | bytea | null | | For EMAIL_VERIFICATION by code |
| attempts | smallint | NN | 0 | Code attempts (max 5). `CHECK (attempts >= 0)` (DBA-15) |
| expires_at | timestamptz | NN | | |
| consumed_at | timestamptz | null | | |
| created_at | timestamptz | NN | now() | |
| created_by | uuid | null | | FK users (admin who invited) |

- `uq_user_action_tokens__token_hash (token_hash)`.
- `ix_user_action_tokens__user_purpose (user_id, purpose) WHERE consumed_at IS NULL`: invalidate older open tokens when a new one is issued.
- `ix_user_action_tokens__expires (expires_at)` (DBA-10): purge (consumed or expired + `USER_ACTION_TOKENS` period, 30 days; DBA-14).
- `ix_user_action_tokens__user (user_id)` (full, v1.1): anonymization deletes **all** of a user's tokens, including
  consumed ones, which the partial index above does not cover.

#### `user_devices`
Push tokens (FCM; iOS via APNs through FCM). Clients only in Phase 1.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | NN | | FK users CASCADE |
| platform | text | NN | | `CHECK IN ('ANDROID','IOS','WEB')` (WEB reserved) |
| push_token | varchar(512) | NN | | |
| app_version | varchar(32) | null | | For forced update (NFR-20) |
| language | text | null | | Device UI language hint |
| created_at | timestamptz | NN | now() | |
| last_seen_at | timestamptz | NN | now() | |
| disabled_at | timestamptz | null | | FCM reported the token invalid |

- `uq_user_devices__push_token (push_token)`: a token moves to the last user who registered it.
- `ix_user_devices__user_active (user_id) WHERE disabled_at IS NULL`: push fan-out.
- Retention (DBA-14): deleted when `disabled_at` + `USER_DEVICES_DISABLED` (30 days) or `last_seen_at` older than
  `USER_DEVICES_UNSEEN` (180 days). Small table (≤ 50k rows), no extra index. `refresh_tokens.device_id` is SET NULL
  (indexed, DBA-3).

#### `consents`
PDPL consent record (NFR-13). Insert-only by convention (no DB enforcement **[TL?]**).

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| user_id | uuid | NN | | FK users RESTRICT |
| document_type | text | NN | | `CHECK IN ('TERMS','PRIVACY')` |
| document_version | varchar(20) | NN | | e.g. `2026-12` |
| language | text | NN | | `CHECK IN ('AR','EN')` |
| channel | text | NN | | `CHECK IN ('WEB','MOBILE')` |
| accepted_at | timestamptz | NN | now() | |
| ip | inet | null | | Nulled on anonymization |

- `ix_consents__user (user_id, document_type, accepted_at DESC)`: current accepted version.

#### `security_events` (append-only, AUD-08)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| occurred_at | timestamptz | NN | now() | |
| event_type | text | NN | | CHECK IN (`SIGN_IN_SUCCEEDED`, `SIGN_IN_FAILED`, `MFA_SUCCEEDED`, `MFA_FAILED`, `OTP_REQUESTED`, `OTP_VERIFIED`, `OTP_FAILED`, `OTP_RATE_LIMITED`, `ACCOUNT_LOCKED`, `PASSWORD_RESET_REQUESTED`, `PASSWORD_RESET_COMPLETED`, `PASSWORD_CHANGED`, `EMAIL_VERIFIED`, `INVITATION_ACCEPTED`, `LOGIN_LINKED`, `LOGIN_UNLINKED`, `REFRESH_TOKEN_REUSE`, `SIGNED_OUT`, `ACCOUNT_DELETED`) |
| outcome | text | NN | | `CHECK IN ('SUCCESS','FAILURE')` |
| user_id | uuid | null | | FK users RESTRICT. Null when the identifier is unknown |
| method | text | null | | `CHECK IN ('PASSWORD','OTP','GOOGLE','APPLE','MFA_SMS','MFA_EMAIL','REFRESH')` |
| identifier_hash | bytea | null | | HMAC of the typed email/mobile: lets us correlate attacks without storing raw personal data |
| failure_reason | varchar(64) | null | | e.g. `bad_password`, `locked`, `deactivated` |
| ip | inet | null | | |
| user_agent | varchar(512) | null | | |
| correlation_id | varchar(64) | null | | |

- `ix_security_events__user_time (user_id, occurred_at DESC)`: admin view of a user's security history.
- `ix_security_events__time_brin` **BRIN** `(occurred_at)` (v1.1 replaces the btree; DBA-10): retention purge and
  the admin security log, which always has a date range (default: last 7 days).
- Retention: `SECURITY_EVENTS` period, **24 months** (v1.1, DBA-12; was 5 years) **[client / PDPL counsel to confirm]**.
  Purge through the trigger exception (§3.6).
- `ix_security_events__identifier_time (identifier_hash, occurred_at DESC) WHERE outcome = 'FAILURE'`: brute-force analysis.

### 2.2 Users (freelancers)

#### `freelancer_profiles` [A] · xmin
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| user_id | uuid | NN | | PK, FK users RESTRICT |
| bio | text | null | | ≤ 1000 (FR-12) |

The admin-created freelancer = `users` row + `role_grants(FREELANCER)` + this row + ≥1 work role (FR-12, BR-02).

#### `freelancer_work_roles`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| freelancer_id | uuid | NN | | FK freelancer_profiles(user_id) CASCADE |
| work_role | text | NN | | `CHECK IN ('DESIGNER','IMPLEMENTER')` |
| granted_at | timestamptz | NN | now() | |
| granted_by | uuid | null | | FK users |

- PK `(freelancer_id, work_role)`; `ix_freelancer_work_roles__role (work_role)`: candidate lists (FR-38). Kept
  (DBA-9 marked it optional; harmless at ≤ 400 rows).
- BR-03 "at least one": deferred constraint trigger `trg_freelancer_work_roles_min_one` (on DELETE, checks a row remains
  unless the profile is being deleted) + code. Kept by ER-11. **Write skew (DBA-11):** the function first runs
  `PERFORM 1 FROM app.freelancer_profiles WHERE user_id = OLD.freelancer_id FOR UPDATE;`. Changes logged in
  `audit_log` (AUD-06).

#### `freelancer_services`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| freelancer_id | uuid | NN | | FK freelancer_profiles CASCADE |
| catalog_service_id | uuid | NN | | FK catalog_services RESTRICT |
| enabled_at | timestamptz | NN | now() | |
| enabled_by | uuid | null | | FK users |

- PK `(freelancer_id, catalog_service_id)`; `ix_freelancer_services__catalog (catalog_service_id)`: eligible candidates for a service (BR-04, FR-38).
- Consistency with work role (enabling I-xx needs IMPLEMENTER) is checked in code (cross-table).

#### `freelancer_cities`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| freelancer_id | uuid | NN | | FK freelancer_profiles CASCADE |
| city_id | uuid | NN | | FK cities RESTRICT |

- PK `(freelancer_id, city_id)`; `ix_freelancer_cities__city (city_id)`: city match warning and filter (BR-04, FR-17).

#### View `v_freelancer_overview` (FR-17, FR-38, FR-67)
Read-only view, not a table: per freelancer → status, work roles (array), enabled service ids, city ids,
`open_workload` = count of `service_assignments` in `AWAITING_CLIENT_APPROVAL`/`ACTIVE`, `pending_offers` = count in
`OFFERED`, `avg_rating`, `ratings_count`. Served by the indexes on `service_assignments` and `ratings`. At 200
freelancers a plain view is enough; a materialized view is not needed. **Admin-only** (OQ-5).

### 2.3 Catalog and lookups

#### `catalog_services` [A] · xmin (FR-18..FR-20, SRS §6.2)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app (seed: fixed) | PK |
| code | varchar(10) | NN | | `CHECK (code ~ '^[DI]-[0-9]{2,3}$')`. Immutable |
| name_ar | varchar(150) | NN | | |
| name_en | varchar(150) | NN | | |
| description_ar | text | null | | ≤ 2000 |
| description_en | text | null | | ≤ 2000 |
| service_type | text | NN | | `CHECK IN ('DESIGN','IMPLEMENTATION')` |
| design_requirement | text | NN | 'NONE' | `CHECK IN ('NONE','REQUIRED','OPTIONAL')` |
| is_active | boolean | NN | true | Stop/reactivate (FR-20) |
| display_order | integer | NN | 0 | `CHECK (display_order >= 0)` (DBA-15) |

- `uq_catalog_services__code (code)`.
- `ck_catalog_services__design_requirement`: `(service_type = 'DESIGN' AND design_requirement = 'NONE') OR
  (service_type = 'IMPLEMENTATION' AND design_requirement IN ('REQUIRED','OPTIONAL'))`.
- `ck_catalog_services__code_prefix`: `left(code,1) = CASE service_type WHEN 'DESIGN' THEN 'D' ELSE 'I' END`.
- `ix_catalog_services__active_order (display_order) WHERE is_active`: public catalog list.
- Trigger `trg_catalog_services_guard` (BEFORE UPDATE): raises if `code` changes, or if `service_type` changes while a
  `project_services` row uses the service (FR-19). Also checked in code.
- Every change is written to `audit_log` (AUD-06).

#### Lookups: `property_types`, `design_styles`, `space_types`, `cities` [A] (FR-21, FR-71)
Four tables with the same shape (separate tables so each FK points to the right list):

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app (seed: fixed) | PK |
| code | varchar(40) | NN | | `CHECK (code ~ '^[A-Z0-9_]+$')`, immutable (trigger as above) |
| name_ar | varchar(100) | NN | | |
| name_en | varchar(100) | NN | | |
| is_active | boolean | NN | true | Inactive = not offered for new projects; existing rows keep it |
| display_order | integer | NN | 0 | `CHECK (display_order >= 0)` (DBA-15) |

- `uq_<table>__code (code)`; `uq_<table>__name_en (lower(name_en))`; `uq_<table>__name_ar (app.normalize_search(name_ar))`
  (v1.1, DBA-5): no duplicate names, also not near-duplicate Arabic spellings (أ/ا, ة/ه, ى/ي, tashkeel). Expression
  index, created with `migrationBuilder.Sql`.
- `ix_<table>__active_order (display_order) WHERE is_active`: dropdowns.
- Changes logged in `audit_log` (AUD-06).

### 2.4 Projects

#### `reference_counters`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| counter_key | varchar(20) | NN | | PK, e.g. `PRJ-2026` |
| last_value | bigint | NN | 0 | `CHECK (last_value >= 0)` |

See §3.3 for the generation statement.

#### `projects` [A] · xmin (FR-22..FR-28)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| reference | varchar(20) | NN | | `PRJ-YYYY-NNNNNN` (§3.3) |
| client_id | uuid | NN | | FK users RESTRICT |
| title | varchar(150) | NN | | Required even for a draft (list label) |
| status | text | NN | 'DRAFT' | `CHECK IN ('DRAFT','ACTIVE','COMPLETED','CANCELLED')`. Derived, written only by the Workflow module (BR-24) |
| property_type_id | uuid | null | | FK property_types RESTRICT |
| city_id | uuid | null | | FK cities RESTRICT |
| district | varchar(100) | null | | Personal (anonymized) |
| address_text | varchar(500) | null | | Personal (anonymized). Shown to the implementer only after acceptance (OQ-4) |
| location_lat | numeric(9,6) | null | | Optional map pin. `CHECK BETWEEN -90 AND 90`. Personal |
| location_lng | numeric(9,6) | null | | `CHECK BETWEEN -180 AND 180`. Personal |
| total_area_m2 | numeric(10,2) | null | | `CHECK > 0` |
| floors | smallint | null | | `CHECK BETWEEN 1 AND 200` |
| requirements | text | null | | ≤ 5000 |
| style_notes | text | null | | Free text styles (FR-22d), ≤ 1000 |
| product_notes | text | null | | "Required products" free text (FR-22h), ≤ 2000 |
| budget_from_sar | numeric(14,2) | null | | `CHECK >= 0` |
| budget_to_sar | numeric(14,2) | null | | `CHECK >= 0` |
| expected_completion_date | date | null | | Future date checked in code at save/submit (CHECK cannot use `now()`) |
| last_service_no | smallint | NN | 0 | Per-project service counter (§3.3) |
| submitted_at | timestamptz | null | | |
| work_started_at | timestamptz | null | | First service IN_PROGRESS → project fields locked for the client (FR-26) |
| closed_at | timestamptz | null | | Reached COMPLETED or CANCELLED. **Retention anchor**: purge after `PROJECT_CLOSED` (5 years, §3.6) |
| title_search | text | NN | generated | `GENERATED ALWAYS AS (app.normalize_search(title)) STORED` (DBA-5, §3.8) |

- `uq_projects__reference (reference)`.
- `ck_projects__budget_range`: `budget_from_sar IS NULL OR budget_to_sar IS NULL OR budget_from_sar <= budget_to_sar`.
- `ck_projects__submitted_required` (FR-23): `status = 'DRAFT' OR (submitted_at IS NOT NULL AND property_type_id IS NOT NULL
  AND city_id IS NOT NULL AND total_area_m2 IS NOT NULL AND requirements IS NOT NULL)`. "At least one service" is checked
  in code at submit (cross-table, BR-05).
- `ck_projects__closed`: `(status IN ('COMPLETED','CANCELLED')) = (closed_at IS NOT NULL)`.
- `ix_projects__client_created (client_id, created_at DESC)`: client's project list (FR-65, DA-01).
- `ix_projects__status_submitted (status, submitted_at DESC) WHERE status <> 'DRAFT'`: admin list with status filter (FR-65).
- `ix_projects__city (city_id)`, `ix_projects__property_type (property_type_id)`: filters + FK.
- `ix_projects__title_search_trgm` GIN (`title_search gin_trgm_ops`): search box (FR-65), Arabic-normalized (DBA-5).
- Reference search uses `=` or a prefix `LIKE 'PRJ-2026-0001%'` on `uq_projects__reference`, created with
  `varchar_pattern_ops` (v1.1; `ix_projects__reference_trgm` dropped, DBA-9).
- `ix_projects__closed (closed_at) WHERE closed_at IS NOT NULL`: retention purge selection (§3.6).
- `ix_projects__draft_inactive (updated_at) WHERE status = 'DRAFT'`: draft purge and 30-day notice (DBA-14, §3.6).

#### `draft_purge_notices` (v1.1, DBA-14)
Marks drafts that were told "this draft will be deleted in 30 days". Kept outside `projects` so the notice job does not
change `projects.updated_at` (the inactivity clock) or `xmin`.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| project_id | uuid | NN | | PK, FK projects CASCADE |
| notified_at | timestamptz | NN | now() | In-app notice (and email) sent |
| purge_after | timestamptz | NN | | `notified_at` + `DRAFT_PURGE_NOTICE` (30 days) |

- A notice is void when `projects.updated_at > notified_at` (the client edited the draft); the job deletes it and the
  clock restarts. No extra index (PK only; ≤ a few thousand rows).

#### `project_spaces` [A] (FR-22b)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_id | uuid | NN | | FK projects CASCADE |
| space_type_id | uuid | NN | | FK space_types RESTRICT |
| count | smallint | NN | 1 | `CHECK BETWEEN 1 AND 100` |
| area_m2 | numeric(8,2) | null | | `CHECK > 0` |
| notes | varchar(500) | null | | |
| sort_order | smallint | NN | 0 | |

- `ix_project_spaces__project (project_id)`; `ix_project_spaces__space_type (space_type_id)`.

#### `project_styles` (FR-22d)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| project_id | uuid | NN | | FK projects CASCADE |
| design_style_id | uuid | NN | | FK design_styles RESTRICT |

- PK `(project_id, design_style_id)`; `ix_project_styles__style (design_style_id)`.

#### `project_references` [A] (FR-22g, FR-26, FR-30b)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_id | uuid | NN | | FK projects CASCADE |
| purpose | text | NN | 'GENERAL' | `CHECK IN ('GENERAL','CLIENT_DESIGN')` |
| project_service_id | uuid | null | | FK project_services CASCADE. Set for CLIENT_DESIGN (client's existing design attached to an implementation service, FR-30b / BR-08) |
| kind | text | NN | | `CHECK IN ('FILE','LINK')` |
| file_id | uuid | null | | FK files RESTRICT |
| url | varchar(2048) | null | | `CHECK (url ~ '^https://')` |
| title | varchar(200) | null | | |
| note | varchar(1000) | null | | |
| sort_order | smallint | NN | 0 | |

- `ck_project_references__kind`: `(kind = 'FILE' AND file_id IS NOT NULL AND url IS NULL) OR (kind = 'LINK' AND url IS NOT NULL AND file_id IS NULL)`.
- `ck_project_references__purpose`: `(purpose = 'CLIENT_DESIGN') = (project_service_id IS NOT NULL)`.
- `ix_project_references__project (project_id, sort_order)`; `ix_project_references__service (project_service_id) WHERE project_service_id IS NOT NULL`; `ix_project_references__file (file_id)`.
- Deletion allowed only until `projects.work_started_at` (FR-26), checked in code.

#### `project_services` [A] · **xmin** (FR-29..FR-34, §4)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_id | uuid | NN | | FK projects CASCADE (only drafts can be deleted; history FKs block the rest) |
| service_no | smallint | NN | | 1, 2, 3… within the project. `CHECK (service_no BETWEEN 1 AND 99)` |
| reference | varchar(24) | NN | | `PRJ-2026-000123-S02` |
| catalog_service_id | uuid | NN | | FK catalog_services RESTRICT |
| service_type | text | NN | | Snapshot of `catalog_services.service_type` (immutable once used, FR-19). `CHECK IN ('DESIGN','IMPLEMENTATION')` |
| status | text | NN | 'DRAFT' | `CHECK IN ('DRAFT','WAITING_FOR_DESIGN','SUBMITTED','PENDING_ACCEPTANCE','PENDING_CLIENT_APPROVAL','IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION','ON_HOLD','COMPLETED','CANCELLED')`. `DRAFT` = project not submitted yet (not an SRS state, no history row) **[TL?]** |
| resume_status | text | null | | State to return to after ON_HOLD (T-18). `CHECK IN ('IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION')` |
| awaiting_return_status | text | null | | State to return to after AWAITING_CLIENT (T-12). `CHECK IN ('IN_PROGRESS','REVISION')`. Needed because a service can go AWAITING_CLIENT → ON_HOLD → AWAITING_CLIENT → back (see §6 P-1) |
| status_changed_at | timestamptz | NN | now() | Queue order, reminders, dashboards |
| revisions_used | smallint | NN | 0 | BR-12, per service over its life |
| revisions_allowed | smallint | NN | 3 | Raised by admin grants (FR-46) |
| current_freelancer_id | uuid | null | | FK users RESTRICT (BR-06: one at a time) |
| current_assignment_id | uuid | null | | Composite FK `(current_assignment_id, id, current_freelancer_id)` → `service_assignments (id, project_service_id, freelancer_id)` RESTRICT, DEFERRABLE INITIALLY DEFERRED (DBA-6) |
| is_handover_offer | boolean | NN | false | True while the current assignment is a hand-over (T-06..T-10) |
| linked_design_service_id | uuid | null | | Self-FK (FR-30..FR-32) |
| linked_design_type | text | null | | `GENERATED ALWAYS AS (CASE WHEN linked_design_service_id IS NOT NULL THEN 'DESIGN' END) STORED`; part of the composite FK below |
| client_note | text | null | | ≤ 2000 (FR-34) |
| submitted_at | timestamptz | null | | T-01/T-02 time |
| started_at | timestamptz | null | | First IN_PROGRESS |
| completed_at | timestamptz | null | | |
| cancelled_at | timestamptz | null | | |

`last_client_reminder_at` was **removed** in v1.1 (DBA-7): the N-21 client-reminder marker is in `service_reminders`
(§2.5), so the reminder job no longer changes `xmin` and no longer causes spurious `409 status_changed`.

Keys and constraints:
- `uq_project_services__reference (reference)`; `uq_project_services__project_no (project_id, service_no)`.
- `uq_project_services__project_catalog (project_id, catalog_service_id) WHERE status <> 'CANCELLED'` (**v1.1, ER-4,
  DBA-18**): partial unique index. BR-05 holds for live services; a cancelled service leaves the index, so the same
  catalog service can be requested again in the project. Code enforces BR-05 as written in the SRS (client question Q-5).
- `uq_project_services__id_project_type (id, project_id, service_type)`: target of the link FK.
- `uq_project_services__id_project (id, project_id)` (DBA-6): target of the composite FKs from `service_assignments`,
  `service_status_history`, `assignment_history`, `ratings` (§3.9).
- `ck_project_services__current_pair` (DBA-6): `(current_assignment_id IS NULL) = (current_freelancer_id IS NULL)`.
  The workflow sets and clears both together; with MATCH SIMPLE this guarantees the composite FK is always checked
  when a current assignment exists, so `current_freelancer_id` always equals the assignment's freelancer.
- `fk_project_services__linked_design`: `(linked_design_service_id, project_id, linked_design_type) REFERENCES
  project_services (id, project_id, service_type) ON DELETE RESTRICT`: the linked service must be a **DESIGN** service
  of the **same project** (FR-30, FR-32, BR-08), enforced by the database. (MATCH SIMPLE: no check when not linked.)
  **[TL?: verify the generated-column FK in an Npgsql migration; fallback = constraint trigger]**
- `ck_project_services__link_only_impl`: `linked_design_service_id IS NULL OR service_type = 'IMPLEMENTATION'`.
- `ck_project_services__handover_only_impl`: `NOT is_handover_offer OR service_type = 'IMPLEMENTATION'`.
- `ck_project_services__pca_is_handover`: `status <> 'PENDING_CLIENT_APPROVAL' OR is_handover_offer`.
- `ck_project_services__revisions`: `revisions_used >= 0 AND revisions_allowed >= 0 AND revisions_used <= revisions_allowed` (BR-12).
- `ck_project_services__resume`: `(status = 'ON_HOLD') = (resume_status IS NOT NULL)`.
- `ck_project_services__awaiting_return`: `awaiting_return_status IS NULL OR status IN ('AWAITING_CLIENT','ON_HOLD')`
  and `status <> 'AWAITING_CLIENT' OR awaiting_return_status IS NOT NULL`.
- `ck_project_services__no_freelancer`: `status NOT IN ('DRAFT','WAITING_FOR_DESIGN','SUBMITTED') OR (current_freelancer_id IS NULL AND current_assignment_id IS NULL)`.
- `ck_project_services__has_freelancer`: `status NOT IN ('PENDING_ACCEPTANCE','PENDING_CLIENT_APPROVAL','IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION','ON_HOLD','COMPLETED') OR current_freelancer_id IS NOT NULL`.
- `ck_project_services__final_dates`: `(status = 'COMPLETED') = (completed_at IS NOT NULL)` and `(status = 'CANCELLED') = (cancelled_at IS NOT NULL)`.
- `ck_project_services__waiting_linked`: `status <> 'WAITING_FOR_DESIGN' OR linked_design_service_id IS NOT NULL` (FR-48).

Indexes (query served):
- Project page (FR-28) uses `uq_project_services__project_no (project_id, service_no)`; the duplicate
  `ix_project_services__project` was dropped in v1.1 (DBA-9).
- `ix_project_services__current_assignment (current_assignment_id) WHERE current_assignment_id IS NOT NULL` (DBA-3):
  FK check when assignments are purged.
- `ix_project_services__queue (status_changed_at) WHERE status = 'SUBMITTED'`: admin queue, oldest first (FR-35).
- `ix_project_services__pending_offers (status_changed_at) WHERE status = 'PENDING_ACCEPTANCE'`: offers > 48 h (FR-40, FR-67, N-21).
- `ix_project_services__client_wait (status_changed_at) WHERE status IN ('DELIVERED','AWAITING_CLIENT','PENDING_CLIENT_APPROVAL')`: client 3-day reminder (N-21).
- `ix_project_services__on_hold (status_changed_at) WHERE status = 'ON_HOLD'`: dashboard (FR-67).
- `ix_project_services__revision_limit (project_id) WHERE revisions_used >= revisions_allowed AND status NOT IN ('COMPLETED','CANCELLED')`: revision-limit cases (FR-67).
- `ix_project_services__freelancer_status (current_freelancer_id, status) WHERE current_freelancer_id IS NOT NULL`: freelancer list and dashboard, BR-22 check (FR-65, FR-68).
- `ix_project_services__status (status, catalog_service_id)`: admin dashboard counts by status, filters by service (FR-65, FR-67).
- `ix_project_services__catalog (catalog_service_id)`: FK + "type cannot change once used" (FR-19); used by
  `trg_catalog_services_guard`, must stay (DBA-11.3, DBA-18).
- Storage: `fillfactor = 90` (DBA-17; frequent status updates stay HOT).
- About 15 indexes (including uniques) after v1.1: acceptable at this volume; each new index needs a named query (DBA-9).
- `ix_project_services__linked_design (linked_design_service_id) WHERE linked_design_service_id IS NOT NULL`: T-16 → T-06/T-07 fan-out (FR-49), BR-19.

Status, `resume_status`, `awaiting_return_status`, `revisions_*`, `current_*`, `is_handover_offer` are written **only**
by `IWorkflowService` (architecture §4.1).

### 2.5 Workflow

#### `service_status_history` (append-only, AUD-01, AUD-03, AUD-05)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app v7 | PK (time-ordered) |
| seq | bigint | NN | identity | `GENERATED ALWAYS AS IDENTITY`, unique. Stable order inside one transaction (DBA-8): timelines order by `seq` |
| project_service_id | uuid | NN | | Composite FK `(project_service_id, project_id)` → `project_services (id, project_id)` RESTRICT (DBA-6) |
| project_id | uuid | NN | | Denormalized (project timeline); guaranteed by the composite FK |
| transition_code | text | NN | | `CHECK (transition_code ~ '^T-(0[1-9]|1[0-9]|2[0-2])$')` |
| from_status | text | null | | Null for T-01/T-02. Same CHECK list as `project_services.status` minus DRAFT |
| to_status | text | NN | | Same CHECK list |
| actor_type | text | NN | | `CHECK IN ('USER','SYSTEM')` |
| actor_user_id | uuid | null | | FK users RESTRICT |
| actor_role | text | null | | `CHECK IN ('CLIENT','FREELANCER','ADMIN')`: role **used** for this action |
| freelancer_id | uuid | null | | FK users. Current freelancer **after** the transition (AUD-05 freelancer filter) |
| assignment_id | uuid | null | | FK service_assignments RESTRICT |
| reason | text | null | | ≤ 2000. Required by §4.2 (checked in code, BR-14) |
| trigger_event | varchar(200) | null | | AUD-03, e.g. `DESIGN_COMPLETED:PRJ-2026-000123-S01`, `REMINDER` |
| triggered_by_service_id | uuid | null | | FK project_services (the design service for T-06/T-07) |
| revisions_used | smallint | NN | | Counter value after the transition (timeline shows "round 2 of 3") |
| correlation_id | varchar(64) | null | | Request trace |
| occurred_at | timestamptz | NN | now() | UTC |

- `ck_service_status_history__actor`: `(actor_type = 'SYSTEM' AND actor_user_id IS NULL AND actor_role IS NULL) OR (actor_type = 'USER' AND actor_user_id IS NOT NULL AND actor_role IS NOT NULL)`.
- `ck_service_status_history__system_trigger`: `actor_type <> 'SYSTEM' OR trigger_event IS NOT NULL` (AUD-03).
- `uq_ssh__seq (seq)`.
- `ix_ssh__service_seq (project_service_id, seq)`: service timeline (FR-66); also serves the composite FK.
- `ix_ssh__project_seq (project_id, seq)`: project timeline (FR-28); purge by project.
- `ix_ssh__actor_time (actor_user_id, occurred_at DESC) WHERE actor_user_id IS NOT NULL`: admin "what did this user do".
- `ix_ssh__freelancer (freelancer_id, project_service_id) WHERE freelancer_id IS NOT NULL`: AUD-05 freelancer view.
- `ix_ssh__assignment (assignment_id) WHERE assignment_id IS NOT NULL` (DBA-3): FK check on assignment purge.
- `ix_ssh__triggered_by (triggered_by_service_id) WHERE triggered_by_service_id IS NOT NULL` (DBA-3): FK check on
  draft-service delete / purge.
- Self-transitions: no `from_status <> to_status` CHECK (DBA-15 optional item not adopted; the legal from/to pairs live
  in the code transition table, BR-13).
- Retention: purged with its project (`PROJECT_CLOSED`, trigger exception §3.6).

#### `service_reminders` (v1.1, DBA-7)
"Already reminded" markers written by the reminder jobs, kept out of `project_services` so they do not change its `xmin`.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| project_service_id | uuid | NN | | FK project_services CASCADE |
| kind | text | NN | | `CHECK IN ('CLIENT_RESPONSE')` (N-21 client 3-day reminder; extensible) |
| last_sent_at | timestamptz | NN | | |

- PK `(project_service_id, kind)`. Upsert `INSERT … ON CONFLICT (project_service_id, kind) DO UPDATE`.
- The reminder query uses `ix_project_services__client_wait` (`status_changed_at < now() - 3 days`) and skips services
  with a row whose `last_sent_at >= status_changed_at` (already reminded for this wait).
- `service_assignments.last_reminder_at` (offer reminder) stays on its table: that table has no concurrency token.

#### `service_info_requests` [A] (FR-41, T-11/T-12)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_service_id | uuid | NN | | FK project_services RESTRICT |
| asked_by | uuid | NN | | FK users (freelancer) |
| question | text | NN | | ≤ 2000 (also stored as `reason` of the T-11 history row) |
| asked_at | timestamptz | NN | now() | |
| status | text | NN | 'OPEN' | `CHECK IN ('OPEN','ANSWERED','CLOSED')` (CLOSED = the service was reassigned/cancelled/put on hold and resumed elsewhere) |
| answer | text | null | | ≤ 5000 |
| answered_by | uuid | null | | FK users (client) |
| answered_at | timestamptz | null | | |

- `uq_service_info_requests__one_open (project_service_id) WHERE status = 'OPEN'`.
- `ck_service_info_requests__answered`: `(status = 'ANSWERED') = (answer IS NOT NULL AND answered_at IS NOT NULL)`.
- `ix_service_info_requests__service (project_service_id, asked_at)`.

#### `info_request_attachments`
`(info_request_id FK CASCADE, file_id FK RESTRICT)` PK both; `ix_info_request_attachments__file (file_id)`. Files the
client attaches to the reply (API `reply.fileIds`).

### 2.6 Assignments

Two tables: `service_assignments` is the **current state of each offer/assignment** (mutable, easy to query:
pending offers, workload, past declines, DA-02 access); `assignment_history` is the **append-only event log**
(AUD-02). Every change to a `service_assignments` row writes one `assignment_history` row in the same transaction.

#### `service_assignments` [A]
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_service_id | uuid | NN | | Composite FK `(project_service_id, project_id)` → `project_services (id, project_id)` RESTRICT (DBA-6) |
| project_id | uuid | NN | | Denormalized for DA-02 and FR-38; guaranteed by the composite FK (a wrong copy can no longer open another client's project to a freelancer) |
| freelancer_id | uuid | NN | | FK users RESTRICT |
| assignment_type | text | NN | | `CHECK IN ('ADMIN_ASSIGNMENT','HANDOVER_OFFER','REASSIGNMENT')` |
| previous_freelancer_id | uuid | null | | FK users. Set for REASSIGNMENT and for the first offer after a decline |
| offered_by | uuid | null | | FK users. Null = System (hand-over, T-06) |
| offered_at | timestamptz | NN | now() | |
| state | text | NN | 'OFFERED' | `CHECK IN ('OFFERED','AWAITING_CLIENT_APPROVAL','ACTIVE','COMPLETED','DECLINED','CLIENT_DECLINED','WITHDRAWN')` |
| responded_at | timestamptz | null | | Freelancer accept/decline |
| decline_reason | text | null | | ≤ 1000 (T-05) |
| client_responded_at | timestamptz | null | | Hand-over T-09/T-10 |
| client_decline_reason | text | null | | ≤ 1000 (T-10) |
| ended_at | timestamptz | null | | |
| end_reason | text | null | | `CHECK IN ('REASSIGNED','SERVICE_CANCELLED','SERVICE_COMPLETED','DECLINED','CLIENT_DECLINED')` |
| last_reminder_at | timestamptz | null | | N-21 offer > 48 h marker |

- `uq_service_assignments__one_open (project_service_id) WHERE state IN ('OFFERED','AWAITING_CLIENT_APPROVAL','ACTIVE')`: **BR-06 in the database**.
- `ck_service_assignments__handover_state`: `state <> 'AWAITING_CLIENT_APPROVAL' OR assignment_type = 'HANDOVER_OFFER'`.
- `ck_service_assignments__declined`: `state <> 'DECLINED' OR (decline_reason IS NOT NULL AND responded_at IS NOT NULL)`; same for `CLIENT_DECLINED` with `client_*`.
- `ck_service_assignments__ended`: `(state IN ('COMPLETED','DECLINED','CLIENT_DECLINED','WITHDRAWN')) = (ended_at IS NOT NULL)`.
- `uq_service_assignments__id_service (id, project_service_id)` and `uq_service_assignments__id_service_freelancer
  (id, project_service_id, freelancer_id)` (DBA-6): targets of the composite FKs from `assignment_history` and
  `project_services.current_assignment_id`.
- `ix_service_assignments__freelancer_state (freelancer_id, state)`: freelancer's offers/work, workload (FR-17, FR-68), BR-22.
- `ix_service_assignments__freelancer_project_all (freelancer_id, project_id) INCLUDE (state)`: `CanViewProject`
  (DA-02) for open and past assignments, chat membership, past freelancers' read-only access (BR-27). The partial
  `..._freelancer_project_open` was dropped in v1.1 (DBA-9).
- `ix_service_assignments__project (project_id)` (DBA-3): draft delete and purge by project.
- `ix_service_assignments__project_declines (project_id, freelancer_id) WHERE state IN ('DECLINED','CLIENT_DECLINED')`: "past declines on this project" (FR-38).
- `ix_service_assignments__service (project_service_id, offered_at)`.
- `ix_service_assignments__offer_reminder (offered_at) WHERE state = 'OFFERED'`: reminder job (FR-40).

#### `assignment_history` (append-only, AUD-02)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app v7 | PK |
| seq | bigint | NN | identity | `GENERATED ALWAYS AS IDENTITY`, unique (DBA-8) |
| assignment_id | uuid | NN | | Composite FK `(assignment_id, project_service_id)` → `service_assignments (id, project_service_id)` RESTRICT (DBA-6) |
| project_service_id | uuid | NN | | Composite FK `(project_service_id, project_id)` → `project_services (id, project_id)` RESTRICT (DBA-6) |
| project_id | uuid | NN | | Denormalized; guaranteed by the composite FK |
| event_type | text | NN | | `CHECK IN ('OFFERED','ACCEPTED','DECLINED','CLIENT_APPROVED','CLIENT_DECLINED','WITHDRAWN','COMPLETED')` |
| assignment_type | text | NN | | Same CHECK as `service_assignments` |
| from_freelancer_id | uuid | null | | FK users. Empty on the first assignment (AUD-02) |
| to_freelancer_id | uuid | NN | | FK users |
| actor_type | text | NN | | `CHECK IN ('USER','SYSTEM')` |
| actor_user_id | uuid | null | | FK users |
| actor_role | text | null | | `CHECK IN ('CLIENT','FREELANCER','ADMIN')` |
| reason | text | null | | Decline / reassign reason |
| trigger_event | varchar(200) | null | | AUD-03 for System |
| status_history_id | uuid | null | | FK service_status_history: the transition that caused it |
| correlation_id | varchar(64) | null | | |
| occurred_at | timestamptz | NN | now() | |

- `ck_assignment_history__actor`: same rule as `service_status_history`.
- `uq_ah__seq (seq)`.
- `ix_ah__service_seq (project_service_id, seq)`: timeline (FR-66); `ix_ah__assignment (assignment_id)` (serves the
  composite FK).
- `ix_ah__to_freelancer (to_freelancer_id, occurred_at DESC)`: freelancer's own events (AUD-05).
- `ix_ah__project (project_id)` (DBA-3): draft delete and purge by project.
- `ix_ah__status_history (status_history_id) WHERE status_history_id IS NOT NULL` (DBA-3): FK check on purge.
- Retention: purged with its project (`PROJECT_CLOSED`, trigger exception §3.6).

### 2.7 Deliverables

#### `delivery_rounds` [A] (FR-42..FR-45)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_service_id | uuid | NN | | FK project_services RESTRICT |
| round_no | smallint | NN | | 1, 2, 3… ("Delivery n") |
| status | text | NN | 'DRAFT' | `CHECK IN ('DRAFT','DELIVERED','ACCEPTED','REVISION_REQUESTED')` |
| freelancer_id | uuid | NN | | FK users: who prepared it (BR-27: stays after reassignment) |
| delivery_note | text | null | | ≤ 2000 (API `deliver.note`) |
| delivered_at | timestamptz | null | | |
| delivered_by | uuid | null | | FK users |
| reviewed_at | timestamptz | null | | |
| reviewed_by | uuid | null | | FK users (client) |
| revision_comment | text | null | | T-14 comments (≤ 5000) |
| revision_no | smallint | null | | Which revision round this request used (1..n) |

- `uq_delivery_rounds__service_round (project_service_id, round_no)`.
- `uq_delivery_rounds__id_service (id, project_service_id)` (DBA-6): target of the composite FK from `deliverables`.
- `ck_delivery_rounds__positive` (DBA-15): `round_no > 0 AND (revision_no IS NULL OR revision_no > 0)`.
- `uq_delivery_rounds__one_draft (project_service_id) WHERE status = 'DRAFT'`.
- `ck_delivery_rounds__delivered`: `status = 'DRAFT' OR (delivered_at IS NOT NULL AND delivered_by IS NOT NULL)`.
- `ck_delivery_rounds__revision`: `(status = 'REVISION_REQUESTED') = (revision_comment IS NOT NULL AND revision_no IS NOT NULL)`.
- `ix_delivery_rounds__freelancer (freelancer_id)`: past freelancer's read-only access to own deliverables (DA-02).

#### `deliverables` [A] (FR-42, FR-43, FR-47, BR-16)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| delivery_round_id | uuid | NN | | Composite FK `(delivery_round_id, project_service_id)` → `delivery_rounds (id, project_service_id)` RESTRICT (DBA-6) |
| project_service_id | uuid | NN | | FK project_services RESTRICT (denormalized for listing; guaranteed by the composite FK) |
| kind | text | NN | | `CHECK IN ('FILE','LINK')` |
| file_id | uuid | null | | FK files RESTRICT. Must be CLEAN at delivery (code) |
| url | varchar(2048) | null | | `CHECK (url ~ '^https://')` (cloud folder, 3D viewer) |
| title | varchar(200) | NN | | |
| note | varchar(1000) | null | | |
| sort_order | smallint | NN | 0 | |

- `ck_deliverables__kind`: same FILE/LINK rule as `project_references`.
- `ix_deliverables__round (delivery_round_id, sort_order)`; `ix_deliverables__service (project_service_id)`; `ix_deliverables__file (file_id)`.
- `ck_deliverables__sort_order`: `sort_order >= 0` (DBA-15; same CHECK on every `sort_order` column).
- Trigger `trg_deliverables_frozen` (**BEFORE INSERT OR UPDATE OR DELETE**, v1.1 DBA-11): raises if the round of
  `NEW.delivery_round_id` (INSERT/UPDATE) or `OLD.delivery_round_id` (UPDATE/DELETE) is not `DRAFT` (FR-47: nothing
  added, changed or removed after delivery; a draft item can be removed). Retention exception for DELETE as in §3.6
  (`created_at`, `PROJECT_CLOSED`).
- BR-16 (≥1 deliverable in the round to deliver) is a Workflow guard in code.

### 2.8 Files

#### `files` [A] (NFR-05, architecture §5)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| storage_key | varchar(300) | NN | | `projects/{projectId}/{purpose}/{fileId}` (or `users/{userId}/...` before a project exists) |
| original_name | varchar(255) | NN | | As uploaded (shown on download) |
| content_type | varchar(127) | NN | | Allow-list checked in code |
| size_bytes | bigint | NN | | `CHECK (size_bytes > 0 AND size_bytes <= 104857600)` (100 MB) |
| sha256 | bytea | null | | Set at `complete`. `CHECK (sha256 IS NULL OR octet_length(sha256) = 32)` |
| purpose | text | NN | | `CHECK IN ('PROJECT_REFERENCE','CLIENT_DESIGN','DELIVERABLE','CHAT_ATTACHMENT','INFO_REPLY')` |
| project_id | uuid | null | | FK projects SET NULL |
| uploaded_by | uuid | NN | | FK users RESTRICT |
| upload_completed_at | timestamptz | null | | Null = presigned PUT issued, not completed |
| scan_status | text | NN | 'PENDING_SCAN' | `CHECK IN ('PENDING_SCAN','CLEAN','INFECTED')` |
| scanned_at | timestamptz | null | | |
| scan_engine | varchar(64) | null | | ClamAV version / signature date |
| attached_at | timestamptz | null | | First attached to a reference/deliverable/message |
| storage_deleted_at | timestamptz | null | | Object removed (infected, orphan, retention) |
| delete_requested_at | timestamptz | null | | v1.1 (DBA-14): set by the draft-delete command (FR-24) and by the draft purge for every file of the draft, **before** the project row is deleted (afterwards `project_id` is NULL and `attached_at` is still set, so the orphan job would never find them) |

- `uq_files__storage_key (storage_key)`.
- `ck_files__scan_done`: `scan_status = 'PENDING_SCAN' OR scanned_at IS NOT NULL`.
- `ix_files__scan_queue (created_at) WHERE scan_status = 'PENDING_SCAN' AND upload_completed_at IS NOT NULL`: worker scan queue.
- `ix_files__orphans (created_at) WHERE attached_at IS NULL AND storage_deleted_at IS NULL`: 24-h orphan cleanup.
- `ix_files__delete_requested (delete_requested_at) WHERE delete_requested_at IS NOT NULL AND storage_deleted_at IS NULL`
  (v1.1): the same cleanup job deletes these objects, then the rows.
- `ix_files__project (project_id)`; `ix_files__uploader (uploaded_by, created_at DESC)`.
- `ix_files__sha256_infected (sha256) WHERE scan_status = 'INFECTED'` (v1.1, DBA-9: partial, forensics only).

### 2.9 Chat

#### `conversations` [A] (FR-53)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_id | uuid | NN | | FK projects RESTRICT. Created at project submission |
| last_message_seq | bigint | NN | 0 | Incremented under row lock when a message is inserted. `CHECK (last_message_seq >= 0)` (DBA-15) |
| last_message_at | timestamptz | null | | Sort projects by activity |

- `uq_conversations__project (project_id)`: one chat per project.
- Storage: `fillfactor = 85`; `last_message_seq` / `last_message_at` are deliberately **not** indexed so per-message
  updates stay HOT (DBA-17).

#### `chat_messages` (immutable, FR-54)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app v7 | PK |
| conversation_id | uuid | NN | | FK conversations RESTRICT |
| seq | bigint | NN | | Per-conversation order (from `conversations.last_message_seq`) |
| sender_user_id | uuid | NN | | FK users RESTRICT ("Deleted user" after anonymization) |
| sender_role | text | NN | | `CHECK IN ('CLIENT','FREELANCER','ADMIN')` (FR-54 shows role) |
| body | text | null | | ≤ 4000. Null allowed when there are attachments |
| created_at | timestamptz | NN | now() | |
| is_hidden | boolean | NN | false | |
| hidden_at | timestamptz | null | | |
| hidden_by | uuid | null | | FK users (admin) |
| hidden_reason | varchar(500) | null | | Logged also in `audit_log` (AUD-07) |

- `uq_chat_messages__conv_seq (conversation_id, seq)`: cursor paging `?before=` (descending scan) and unread counts.
- `ck_chat_messages__hidden`: `(is_hidden) = (hidden_at IS NOT NULL AND hidden_by IS NOT NULL AND hidden_reason IS NOT NULL)`.
- `ck_chat_messages__content`: `body IS NULL OR char_length(body) BETWEEN 1 AND 4000`; "body or ≥1 attachment" checked in code.
- `ix_chat_messages__sender (sender_user_id)`: FK, data export.
- `ck_chat_messages__seq`: `seq > 0` (DBA-15).
- Trigger `trg_chat_messages_immutable` (BEFORE UPDATE OR DELETE): DELETE raises except the retention exception
  (§3.6, `created_at`, `PROJECT_CLOSED`); UPDATE raises unless only `is_hidden`, `hidden_at`, `hidden_by`,
  `hidden_reason` change, and only from not-hidden to hidden.

#### `chat_message_attachments`
`(message_id FK chat_messages RESTRICT, file_id FK files RESTRICT, sort_order smallint)`; PK `(message_id, file_id)`;
`ix_chat_message_attachments__file (file_id)`. Insert-only (covered by the message trigger rule in code).

#### `chat_read_markers` (FR-55, N-19)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| conversation_id | uuid | NN | | FK conversations CASCADE |
| user_id | uuid | NN | | FK users CASCADE |
| last_read_seq | bigint | NN | 0 | |
| last_read_at | timestamptz | null | | |
| digest_notified_seq | bigint | NN | 0 | Highest seq already included in an email digest (N-19 "already sent" marker) |

- PK `(conversation_id, user_id)`; `ix_chat_read_markers__user (user_id)`: unread counters across the user's projects.
- `ck_chat_read_markers__seq`: `last_read_seq >= 0 AND digest_notified_seq >= 0` (DBA-15). Storage: `fillfactor = 85` (DBA-17).
- Unread count = messages with `seq > last_read_seq AND sender_user_id <> me AND NOT is_hidden` (index `uq_chat_messages__conv_seq`).

### 2.10 Ratings

#### `ratings` (FR-61..FR-64, BR-20, OQ-5)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_service_id | uuid | NN | | Composite FK `(project_service_id, project_id)` → `project_services (id, project_id)` RESTRICT (DBA-6) |
| project_id | uuid | NN | | Denormalized; guaranteed by the composite FK |
| freelancer_id | uuid | NN | | FK users RESTRICT (= current freelancer at COMPLETED) |
| client_id | uuid | NN | | FK users RESTRICT |
| stars | smallint | NN | | `CHECK (stars BETWEEN 1 AND 5)` |
| comment | text | null | | ≤ 2000 |
| created_at | timestamptz | NN | now() | |
| comment_hidden | boolean | NN | false | |
| comment_hidden_at | timestamptz | null | | |
| comment_hidden_by | uuid | null | | FK users (admin) |
| comment_hidden_reason | varchar(500) | null | | Also in `audit_log` (AUD-07) |

- `uq_ratings__service (project_service_id)`: one rating per service (FR-62, BR-20).
- `ck_ratings__hidden`: same pattern as chat. `ck_ratings__hidden_needs_comment`: `NOT comment_hidden OR comment IS NOT NULL`.
- `ix_ratings__freelancer (freelancer_id, created_at DESC) INCLUDE (stars)`: average rating (FR-17, FR-38, FR-67).
- `ix_ratings__project (project_id)` (DBA-3): draft delete and purge by project.
- Trigger `trg_ratings_immutable`: DELETE raises except the retention exception (§3.6, `created_at`,
  `PROJECT_CLOSED`); UPDATE allowed only for the `comment_hidden*` columns (FR-62, FR-64).
- Retention (TL decision on DBA-1): ratings are **purged with their project**, so a freelancer's average covers the
  last 5 years of closed projects plus open ones. No `SET NULL` survival model.
- "Service is COMPLETED and actor is its client" is checked in code. **Read access: admins only** (OQ-5); no
  freelancer-facing query exists.

### 2.11 Notifications and outbox

#### `outbox_messages` (NFR-17, architecture §7)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app v7 | PK |
| event_code | text | NN | | `CHECK (event_code ~ '^(N-[0-2][0-9]|[A-Z][A-Z0-9_]{2,59})$')`: N-01..N-22 or internal events such as `FILE_UPLOADED` (v1.1 regex fix, DBA-15) |
| aggregate_type | varchar(40) | NN | | `PROJECT_SERVICE`, `PROJECT`, `CHAT_MESSAGE`, `USER`, `FILE` |
| aggregate_id | uuid | NN | | |
| payload | jsonb | NN | | Ids and codes only (no rendered text, no contact data) |
| correlation_id | varchar(64) | null | | |
| occurred_at | timestamptz | NN | now() | |
| status | text | NN | 'PENDING' | `CHECK IN ('PENDING','PROCESSING','PROCESSED','FAILED','DEAD')` |
| attempts | smallint | NN | 0 | `CHECK (attempts >= 0)` (DBA-15) |
| next_attempt_at | timestamptz | NN | now() | Due time (exponential back-off) **and lease expiry** while `PROCESSING` (DBA-4, §3.7) |
| processed_at | timestamptz | null | | |
| last_error | text | null | | Truncated, no personal data |

`locked_until` was **removed** in v1.1 (DBA-4): a claimed row gets `next_attempt_at = now() + 5 min`, so a crashed
claim becomes due again by itself.

- `ix_outbox_messages__due (next_attempt_at) WHERE status IN ('PENDING','FAILED','PROCESSING')` (v1.1): dispatcher
  poll, including expired leases.
- `ix_outbox_messages__dead (occurred_at) WHERE status = 'DEAD'`: alerting and purge after `OUTBOX_DEAD` (90 days).
- `ix_outbox_messages__processed (processed_at) WHERE status = 'PROCESSED'`: purge after `OUTBOX_PROCESSED` (30 days).
- Storage: `fillfactor = 80, autovacuum_vacuum_scale_factor = 0.02, autovacuum_vacuum_threshold = 1000` (DBA-17).

#### `notification_dispatches`
One row per (event, recipient, channel): retries and idempotency for email/push/SMS (architecture §7).

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| outbox_message_id | uuid | NN | | FK outbox_messages CASCADE (purged together) |
| recipient_user_id | uuid | NN | | FK users RESTRICT |
| channel | text | NN | | `CHECK IN ('IN_APP','EMAIL','PUSH','SMS')` |
| idempotency_key | varchar(200) | NN | | `{outboxId}:{userId}:{channel}` |
| status | text | NN | 'PENDING' | `CHECK IN ('PENDING','SENDING','SENT','FAILED','DEAD','SKIPPED')` (SKIPPED = preference off / no device; SENDING = claimed, v1.1 DBA-4) |
| attempts | smallint | NN | 0 | `CHECK (attempts >= 0)` (DBA-15) |
| next_attempt_at | timestamptz | NN | now() | Due time and lease expiry while `SENDING` (same pattern as the outbox, §3.7) |
| provider_message_id | varchar(128) | null | | |
| sent_at | timestamptz | null | | |
| last_error | text | null | | |

- `uq_notification_dispatches__key (idempotency_key)`.
- `ix_notification_dispatches__due (next_attempt_at) WHERE status IN ('PENDING','FAILED','SENDING')` (v1.1).
- `ix_notification_dispatches__recipient (recipient_user_id, created_at DESC)`: support queries; FK.
- `ix_notification_dispatches__outbox (outbox_message_id)` (DBA-3): CASCADE when the outbox is purged.
- Storage: same as `outbox_messages` (DBA-17). The provider idempotency key makes a second send after an expired
  lease safe.

(`created_at` column NN default now() on this table.)

#### `notifications` (in-app, FR-58, FR-60)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app v7 | PK |
| user_id | uuid | NN | | FK users CASCADE |
| event_code | text | NN | | N-xx |
| template_key | varchar(100) | NN | | Rendered at read time in the user's **current** language (FR-60) |
| params | jsonb | NN | '{}' | **Ids and codes only** (v1.1, DBA-13), e.g. `{"projectId": "…", "serviceId": "…", "clientId": "…", "catalogCode": "D-01"}`. References, titles and names are resolved when the notification is read (the "Deleted user" join already exists), so an anonymized user's name never stays in someone else's inbox |
| project_id | uuid | null | | FK projects SET NULL (link target) |
| project_service_id | uuid | null | | FK project_services SET NULL |
| created_at | timestamptz | NN | now() | |
| read_at | timestamptz | null | | |

- `ix_notifications__user_time (user_id, created_at DESC)`: list (keyset paging).
- `ix_notifications__user_unread (user_id) WHERE read_at IS NULL`: unread counter, mark-all-read.
- `ix_notifications__project (project_id) WHERE project_id IS NOT NULL` and `ix_notifications__service
  (project_service_id) WHERE project_service_id IS NOT NULL` (DBA-3): FK SET NULL on draft delete; purge by project.
- `ix_notifications__created_brin` **BRIN** `(created_at)` (DBA-10): retention purge.
- Retention: `NOTIFICATIONS` period, 12 months (§3.6).

#### `notification_preferences` (FR-59)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| user_id | uuid | NN | | FK users CASCADE |
| category | text | NN | | `CHECK IN ('CHAT_MESSAGES','REMINDERS')`: only categories that may be turned off; workflow categories cannot be stored (FR-59) |
| channel | text | NN | | `CHECK IN ('EMAIL')` (extensible) |
| enabled | boolean | NN | true | |
| updated_at | timestamptz | NN | now() | |

- PK `(user_id, category, channel)`. No row = default (enabled).

### 2.12 Audit

#### `audit_log` (append-only, AUD-06, AUD-07)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app v7 | PK |
| seq | bigint | NN | identity | `GENERATED ALWAYS AS IDENTITY`, unique (DBA-8) |
| occurred_at | timestamptz | NN | now() | |
| actor_type | text | NN | | `CHECK IN ('USER','SYSTEM')` |
| actor_user_id | uuid | null | | FK users RESTRICT |
| actor_role | text | null | | `CHECK IN ('CLIENT','FREELANCER','ADMIN')` |
| action | varchar(60) | NN | | `CHECK (action ~ '^[A-Z][A-Z0-9_]+$')`, e.g. `CATALOG_SERVICE_CREATED`, `CATALOG_SERVICE_UPDATED`, `CATALOG_SERVICE_STOPPED`, `LOOKUP_UPDATED`, `FREELANCER_CREATED`, `FREELANCER_WORK_ROLES_CHANGED`, `FREELANCER_SERVICES_CHANGED`, `FREELANCER_CITIES_CHANGED`, `USER_DEACTIVATED`, `USER_REACTIVATED`, `ADMIN_CREATED`, `ROLE_GRANTED`, `ROLE_REVOKED`, `EXTRA_REVISIONS_GRANTED`, `CHAT_MESSAGE_HIDDEN`, `RATING_COMMENT_HIDDEN`, `ACCOUNT_ANONYMIZED`, `DATA_EXPORTED`, `PROJECT_PURGED`, `DRAFT_PURGED`, `RETENTION_POLICY_CHANGED` (v1.1) |
| entity_type | varchar(40) | NN | | `CHECK IN ('USER','FREELANCER_PROFILE','ROLE_GRANT','CATALOG_SERVICE','PROPERTY_TYPE','DESIGN_STYLE','SPACE_TYPE','CITY','PROJECT','PROJECT_SERVICE','CHAT_MESSAGE','RATING','RETENTION_POLICY')` (`PROJECT`, `RETENTION_POLICY` added in v1.1) |
| entity_id | uuid | NN | | For `RETENTION_POLICY` rows: a v5 UUID of the `policy_key` |
| project_id | uuid | null | | FK projects RESTRICT (service-level actions). `PROJECT_PURGED` rows have `project_id = NULL` and keep only `entity_id` + the reference in `new_values` |
| reason | text | null | | Required for AUD-07 actions (CHECK below) |
| old_values | jsonb | null | | Changed fields only. Personal fields are **masked** (`"email": "changed"`) so anonymization never needs to rewrite this table |
| new_values | jsonb | null | | Same rule |
| correlation_id | varchar(64) | null | | |
| ip | inet | null | | |

- `ck_audit_log__actor`: same rule as the history tables.
- `ck_audit_log__reason`: `action NOT IN ('EXTRA_REVISIONS_GRANTED','CHAT_MESSAGE_HIDDEN','RATING_COMMENT_HIDDEN','USER_DEACTIVATED') OR reason IS NOT NULL`.
- `uq_audit_log__seq (seq)`.
- `ix_audit_log__entity (entity_type, entity_id, seq)`: history of one record, stable order (DBA-8).
- `ix_audit_log__time (occurred_at DESC)`: admin audit screen (`GET /admin/audit-log`) and the 5-year purge (DBA-10).
- `ix_audit_log__actor (actor_user_id, occurred_at DESC)`; `ix_audit_log__action (action, occurred_at DESC)`.
- `ix_audit_log__project (project_id) WHERE project_id IS NOT NULL` (DBA-3): draft delete and purge by project.
- Retention: project rows are purged with their project; other rows after `AUDIT_LOG` (5 years), both through the
  trigger exception (§3.6).

### 2.13 Retention configuration

#### `retention_policies` (v1.1, DBA-1, DBA-12, DBA-14)
Every retention period lives here, **not** in trigger code or C# constants: the periods are pending the client's (and
PDPL counsel's) confirmation and must change without a trigger or code release. Read by the retention jobs (§3.6) and
by the protection triggers (minimum row age for the DELETE exception).

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| policy_key | varchar(40) | NN | | PK. `CHECK (policy_key ~ '^[A-Z][A-Z0-9_]+$')` |
| retain_for | interval | NN | | `CHECK (retain_for >= interval '1 hour')` |
| applies_to | text | NN | | What the period is measured from (documentation, shown on the admin screen) |
| confirmed | boolean | NN | false | `false` = proposed value, pending client / PDPL counsel |
| updated_at | timestamptz | NN | now() | |
| updated_by | uuid | null | | FK users. Null = seed / migration |

Seed rows (fixed keys, values from dba-review §3.1 and the Tech Lead's decisions):

| policy_key | retain_for | applies_to | Protected by trigger? |
|---|---|---|---|
| `PROJECT_CLOSED` | 5 years | `projects.closed_at` → whole project tree incl. ratings, history, chat, deliverables, project audit rows, files | Yes (history, chat, ratings, deliverables, audit) |
| `DRAFT_INACTIVE` | 12 months | `projects.updated_at` of a never-submitted DRAFT | No (no protected rows) |
| `DRAFT_PURGE_NOTICE` | 30 days | notice before the draft purge | — |
| `ACCOUNT_CLOSED` | 5 years | DEACTIVATED, or no sign-in (`users.last_sign_in_at`) and no open project → anonymize | — |
| `AUDIT_LOG` | 5 years | `audit_log.occurred_at` (non-project rows) | Yes |
| `SECURITY_EVENTS` | 24 months | `security_events.occurred_at` | Yes |
| `OTP_REQUESTS` | 30 days | `otp_requests.created_at` | No |
| `REFRESH_TOKENS` | 7 days | after `expires_at` | No |
| `USER_ACTION_TOKENS` | 30 days | after `consumed_at` or `expires_at` | No |
| `USER_DEVICES_DISABLED` | 30 days | after `disabled_at` | No |
| `USER_DEVICES_UNSEEN` | 180 days | `last_seen_at` | No |
| `OUTBOX_PROCESSED` | 30 days | `processed_at` (dispatches CASCADE) | No |
| `OUTBOX_DEAD` | 90 days | `occurred_at` of DEAD rows | No |
| `NOTIFICATIONS` | 12 months | `notifications.created_at` | No |
| `ORPHAN_UPLOADS` | 24 hours | `files.created_at` with `attached_at IS NULL` | No |

- Grants: `SELECT` to `platform_app`, `platform_retention`, `platform_readonly`. `UPDATE` only by a migration (or a
  future admin screen through the API, which writes `audit_log(RETENTION_POLICY_CHANGED)`). `platform_retention`
  cannot change the periods it is checked against.
- A missing row makes the trigger **refuse** the delete (fail closed) and the job skip that rule with an alert.

---

## 3. Cross-cutting design

### 3.1 Append-only and immutability (AUD-04, NFR-21, architecture §10.1)

**Database roles**

| Role | Login | Used by | Rights |
|---|---|---|---|
| `platform_owner` | no | Owns schemas `app` and `hangfire` and **every** object in them | All |
| `platform_migrator` | yes | CI/CD migration step (`dotnet ef database update` / bundle) and the Hangfire schema install | Member of `platform_owner`, with `SET role = platform_owner` so everything it creates is owned by `platform_owner` (DBA-2) |
| `platform_app` | yes | API and Worker (incl. Hangfire) | DML on normal tables; **INSERT, SELECT only** on append-only tables; DML on `hangfire` tables; sequences |
| `platform_retention` | yes | Retention / anonymization / purge jobs (separate connection string, §3.6) | `SELECT, DELETE` on purgeable tables; `UPDATE` on personal columns and `project_services.current_assignment_id`; `INSERT` on `audit_log` (PROJECT_PURGED); nothing else |
| `platform_readonly` | yes | Support / reporting | `SELECT` on non-personal tables; contact data only through masked views (DBA-16); read-only sessions |

**(a) Bootstrap, once per environment, by the provider's admin user (IaC / runbook, not an EF migration).**
Passwords come from the secret manager.

```sql
CREATE DATABASE platform ENCODING 'UTF8' LC_COLLATE 'en_US.UTF-8' LC_CTYPE 'en_US.UTF-8' TEMPLATE template0;
-- (or LOCALE_PROVIDER builtin BUILTIN_LOCALE 'C.UTF-8' on PG 17); acceptance: SELECT show_trgm('مجلس رجال') <> '{}'

CREATE ROLE platform_owner     NOLOGIN;
CREATE ROLE platform_migrator  LOGIN IN ROLE platform_owner;
CREATE ROLE platform_app       LOGIN;
CREATE ROLE platform_retention LOGIN;
CREATE ROLE platform_readonly  LOGIN;
ALTER ROLE platform_migrator SET role = 'platform_owner';      -- objects it creates are owned by platform_owner

\connect platform
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE SCHEMA app      AUTHORIZATION platform_owner;
CREATE SCHEMA hangfire AUTHORIZATION platform_owner;
REVOKE ALL ON DATABASE platform FROM PUBLIC;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
GRANT CONNECT ON DATABASE platform TO platform_app, platform_retention, platform_readonly, platform_migrator;

-- per-role limits (DBA-16)
ALTER ROLE platform_app       SET statement_timeout = '15s';
ALTER ROLE platform_app       SET idle_in_transaction_session_timeout = '30s';
ALTER ROLE platform_app       SET lock_timeout = '5s';
ALTER ROLE platform_migrator  SET lock_timeout = '5s';          -- a migration fails and retries instead of blocking traffic
ALTER ROLE platform_retention SET statement_timeout = '5min';
ALTER ROLE platform_readonly  SET statement_timeout = '60s';
ALTER ROLE platform_readonly  SET default_transaction_read_only = on;
ALTER ROLE platform_app       CONNECTION LIMIT 120;             -- API 4 × 30 pool; Worker/Hangfire share it (dba-review §6)
ALTER ROLE platform_readonly  CONNECTION LIMIT 5;
```

**(b) First EF migration (runs as `platform_owner` through `platform_migrator`), `migrationBuilder.Sql`.**

```sql
GRANT USAGE ON SCHEMA app      TO platform_app, platform_retention, platform_readonly;
GRANT USAGE ON SCHEMA hangfire TO platform_app;

ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO platform_app;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app
    GRANT SELECT ON TABLES TO platform_readonly;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app, hangfire
    GRANT USAGE, SELECT ON SEQUENCES TO platform_app;           -- user_claims.id, identity columns (seq)
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA hangfire
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO platform_app;
ALTER DEFAULT PRIVILEGES FOR ROLE platform_owner IN SCHEMA app
    GRANT EXECUTE ON FUNCTIONS TO platform_app, platform_retention, platform_readonly;
```

**(c) Per-table grants (in the migration that creates the table; checklist item in migration review, DBA-2).**

```sql
-- append-only tables: remove what the default privileges gave
REVOKE UPDATE, DELETE, TRUNCATE ON
    app.service_status_history, app.assignment_history, app.audit_log, app.security_events
    FROM platform_app;
REVOKE INSERT, UPDATE, DELETE ON app.retention_policies FROM platform_app;   -- read-only config

-- platform_readonly: no secrets, no raw contact data (DBA-16)
REVOKE SELECT ON app.refresh_tokens, app.otp_requests, app.user_action_tokens, app.user_devices,
                 app.users, app.external_logins, app.consents, app.security_events,
                 app.projects, app.chat_messages
    FROM platform_readonly;
CREATE VIEW app.v_support_users AS            -- owner = platform_owner; security_invoker = false (default)
    SELECT u.id, u.full_name, u.status, u.preferred_language, u.email_confirmed, u.mobile_confirmed,
           regexp_replace(u.email, '^(.).*(@.*)$', '\1***\2')             AS email_masked,
           CASE WHEN u.mobile_e164 IS NOT NULL THEN '***' || right(u.mobile_e164, 3) END AS mobile_masked,
           u.created_at, u.last_sign_in_at, u.anonymized_at
    FROM app.users u;
CREATE VIEW app.v_support_projects AS         -- no district, address_text, location_lat/lng
    SELECT id, reference, client_id, title, status, property_type_id, city_id, total_area_m2,
           budget_from_sar, budget_to_sar, expected_completion_date, submitted_at, work_started_at,
           closed_at, created_at, updated_at
    FROM app.projects;
GRANT SELECT ON app.v_support_users, app.v_support_projects TO platform_readonly;
-- chat bodies, security events and unmasked contact data: only through the API admin screens (logged)

-- platform_retention (§3.6)
GRANT SELECT ON ALL TABLES IN SCHEMA app TO platform_retention;     -- repeated per new table
GRANT DELETE ON
    app.projects, app.project_spaces, app.project_styles, app.project_references, app.project_services,
    app.draft_purge_notices, app.service_reminders, app.service_status_history, app.service_info_requests,
    app.info_request_attachments, app.service_assignments, app.assignment_history, app.delivery_rounds,
    app.deliverables, app.files, app.conversations, app.chat_messages, app.chat_message_attachments,
    app.chat_read_markers, app.ratings, app.notifications, app.audit_log, app.security_events,
    app.otp_requests, app.refresh_tokens, app.user_action_tokens, app.user_devices, app.external_logins,
    app.notification_preferences, app.outbox_messages, app.notification_dispatches
    TO platform_retention;
GRANT UPDATE (current_assignment_id, current_freelancer_id, linked_design_service_id)
    ON app.project_services TO platform_retention;
GRANT UPDATE (full_name, user_name, normalized_user_name, email, normalized_email, mobile_e164,
              password_hash, security_stamp, status, status_changed_at, anonymized_at)
    ON app.users TO platform_retention;
GRANT UPDATE (district, address_text, location_lat, location_lng) ON app.projects TO platform_retention;
GRANT UPDATE (ip) ON app.consents TO platform_retention;
GRANT UPDATE (storage_deleted_at, delete_requested_at) ON app.files TO platform_retention;
GRANT INSERT ON app.audit_log, app.security_events TO platform_retention;   -- PROJECT_PURGED, ACCOUNT_ANONYMIZED
```

**(d) Storage parameters (DBA-17), in the creating migrations.**

```sql
ALTER TABLE app.project_services        SET (fillfactor = 90);
ALTER TABLE app.conversations           SET (fillfactor = 85);
ALTER TABLE app.chat_read_markers       SET (fillfactor = 85);
ALTER TABLE app.outbox_messages         SET (fillfactor = 80, autovacuum_vacuum_scale_factor = 0.02, autovacuum_vacuum_threshold = 1000);
ALTER TABLE app.notification_dispatches SET (fillfactor = 80, autovacuum_vacuum_scale_factor = 0.02, autovacuum_vacuum_threshold = 1000);
ALTER TABLE app.refresh_tokens          SET (autovacuum_vacuum_scale_factor = 0.05);
-- Hangfire queue tables: same autovacuum settings as the outbox; QueuePollInterval >= 15 s
```

**(e) Hangfire.** API and Worker: `UsePostgreSqlStorage(..., new() { SchemaName = "hangfire",
PrepareSchemaIfNecessary = false })`. The deploy pipeline installs/upgrades the Hangfire schema once, as
`platform_migrator`, right after `dotnet ef database update` (a small `Platform.Migrator hangfire-install` step that
runs Hangfire's install script). Job arguments hold ids only, no personal data; Hangfire's default expiry (24 h for
succeeded jobs) is kept (DBA-14).

**(f) CI/CD ownership check after every migration** (fails the pipeline if it returns rows):

```sql
SELECT n.nspname, c.relname, pg_get_userbyid(c.relowner) AS owner
FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname IN ('app','hangfire') AND pg_get_userbyid(c.relowner) <> 'platform_owner';
```

**Trigger (second line of defence, also protects against owner mistakes)**

```sql
CREATE OR REPLACE FUNCTION app.tg_append_only() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    -- the only allowed exception: retention purge of old security events
    IF TG_OP = 'DELETE' AND TG_TABLE_NAME = 'security_events'
       AND session_user = 'platform_retention'
       AND OLD.occurred_at < now() - interval '5 years' THEN
        RETURN OLD;
    END IF;
    RAISE EXCEPTION 'app.%: % is not allowed on an append-only table', TG_TABLE_NAME, TG_OP
        USING ERRCODE = '42501';   -- insufficient_privilege
END $$;

-- for each of service_status_history, assignment_history, audit_log, security_events:
CREATE TRIGGER trg_service_status_history_append_only
    BEFORE UPDATE OR DELETE ON app.service_status_history
    FOR EACH ROW EXECUTE FUNCTION app.tg_append_only();
CREATE TRIGGER trg_service_status_history_no_truncate
    BEFORE TRUNCATE ON app.service_status_history
    FOR EACH STATEMENT EXECUTE FUNCTION app.tg_append_only();
```

- The app never issues UPDATE/DELETE on these tables; EF Core entities for them are mapped with private setters and
  inserted only (an architecture test checks no `Update`/`Remove` on them).
- Only a superuser could disable the trigger. On a managed service the app/migrator roles are not superusers;
  `ALTER TABLE ... DISABLE TRIGGER` by the owner is detectable in the provider's audit log and in migration review.
- **Guarded-immutability triggers** (same idea, column-level): `trg_chat_messages_immutable`,
  `trg_ratings_immutable` (only the hide columns may change, once, from false to true), `trg_deliverables_frozen`
  (no UPDATE/DELETE once the round is not DRAFT), `trg_catalog_services_guard` and the lookup `code` guards.
- History references users by id only; no personal data is copied into history rows (except free-text reasons, §6 P-9).

### 3.2 Concurrency (NFR-18)

- `project_services.xmin` is the concurrency token. The API returns it as `version` and requires it on every action
  (`POST /services/{id}/actions/*`). EF Core adds `WHERE id = @id AND xmin = @version`; 0 rows → `DbUpdateConcurrencyException`
  → 409 `status_changed`.
- `IWorkflowService` runs each transition in one transaction (`READ COMMITTED`): update the service, insert
  `service_status_history`, insert/update `service_assignments` + insert `assignment_history`, update `projects`
  (derived status, `work_started_at`), insert `outbox_messages`.
- **T-16 fan-out:** the design service is updated first, then the linked implementation services are loaded
  `ORDER BY id` and updated in that order (consistent lock order, no deadlocks). Each also uses its own `xmin`.
- **Partial unique indexes as safety nets:** one open assignment per service, one open info request, one draft round,
  one rating per service. If two requests race, the second one fails with a unique violation mapped to 409.
- `projects.status` updates use `projects.xmin` too; two services of the same project finishing at the same time
  retry once on conflict (derived value, safe to recompute).

### 3.3 Reference numbers (FR-25)

- Project reference assigned when the **draft is created**: `PRJ-{yyyy}-{n:000000}`, `yyyy` = year in Asia/Riyadh.
  Gaps from deleted drafts are accepted (references are not invoice numbers) **[TL?: or assign at submit]**.
- Counter: one row per (prefix, year) in `reference_counters`, incremented in the **same transaction** as the insert:

```sql
INSERT INTO app.reference_counters (counter_key, last_value)
VALUES (@key, 1)                         -- @key = 'PRJ-2026'
ON CONFLICT (counter_key) DO UPDATE SET last_value = app.reference_counters.last_value + 1
RETURNING last_value;
```

  The row lock serializes concurrent creations (≈1,000 projects/month, negligible contention); a rollback also rolls
  the counter back, so there are no gaps from failed inserts. No yearly DDL is needed (a PostgreSQL `SEQUENCE` per
  year was considered; it needs a new sequence every year and leaves gaps on rollback).
- Service reference: `UPDATE projects SET last_service_no = last_service_no + 1 ... RETURNING last_service_no` →
  `{projectRef}-S{nn}` (`S01`..`S99`; `CHECK (service_no BETWEEN 1 AND 99)`). Numbers are never reused, even when a
  draft service is removed.
- If a year exceeds 999,999 projects the format widens automatically (`n` is not truncated); `varchar(20)` allows it.

### 3.4 Anonymization (FR-10, NFR-13 PDPL)

Personal data is kept in a small set of columns so deletion never touches history:

| Table | Personal columns | On account deletion |
|---|---|---|
| `users` | full_name, email, normalized_email, mobile_e164, password_hash, security_stamp, user_name | `full_name = 'Deleted user'`, `user_name/normalized_user_name = id`, others NULL; `status = 'DELETED'`, `anonymized_at = now()` |
| `external_logins`, `refresh_tokens`, `user_action_tokens`, `user_devices`, `notification_preferences`, `notifications`, `chat_read_markers` | identifiers, tokens | **deleted** |
| `otp_requests` | destination | rows for the user's mobile/email **deleted** |
| `consents` | ip | ip → NULL (the consent fact is kept) |
| `projects` (owned) | district, address_text, location_lat/lng | NULL. Title, requirements, spaces and budget are kept (project data, not contact data) |
| `files` uploaded by the user that are referenced only by their draft projects | object | storage object deleted, row marked `storage_deleted_at` |
| History tables, `audit_log`, `security_events`, `chat_messages`, `ratings` | **none** (ids only; audit values masked; security events use `identifier_hash`) | **unchanged**: they show "Deleted user" through the users join |

- Runs in one transaction from `DELETE /me` after the FR-10 guard (no service in IN_PROGRESS, AWAITING_CLIENT,
  DELIVERED or REVISION), then writes `audit_log(ACCOUNT_ANONYMIZED)` and `security_events(ACCOUNT_DELETED)`.
- The same routine is used by the 5-year retention job for closed accounts (architecture §10).
- Data export (`GET /me/data-export`) reads the same column inventory.

### 3.5 EF Core mapping notes
- One `AppDbContext` (Identity user context) with `modelBuilder.HasDefaultSchema("app")`; one
  `IEntityTypeConfiguration<T>` per table, grouped by module folder.
- CHECK constraints via `builder.ToTable(t => t.HasCheckConstraint(...))`; partial indexes via `.HasFilter(...)`;
  INCLUDE columns via `.IncludeProperties(...)`; trigram indexes via `.HasMethod("gin").HasOperators("gin_trgm_ops")`;
  generated column via `.HasComputedColumnSql("...", stored: true)`.
- Triggers, functions, grants and roles via `migrationBuilder.Sql(...)` in dedicated migrations (with `Down`).
- `xmin`: `builder.Property(x => x.Version).IsRowVersion()` (Npgsql maps `uint` + IsRowVersion to `xmin`).
- Enums: `HasConversion<string>()` with UPPER_SNAKE names via a shared converter.
- Hangfire: `UsePostgreSqlStorage(..., new() { SchemaName = "hangfire" })`; not part of our migrations.

---

## 4. Seed data

Seeded with `HasData` and **fixed UUIDs** (so migrations are deterministic). Arabic names are drafts by the team, to be
approved by the client (OQ-11 answer). Seed rows have `created_by = NULL` (System).

### 4.1 Catalog services (FR-18, SRS §6.1)
| Order | Code | name_en | name_ar (draft) | Type | design_requirement |
|---|---|---|---|---|---|
| 10 | D-01 | Interior design (concept + layouts + 3D) | التصميم الداخلي (فكرة + مخططات + ثلاثي الأبعاد) | DESIGN | NONE |
| 20 | D-02 | Space planning / layout only | تخطيط المساحات / المخططات فقط | DESIGN | NONE |
| 30 | D-03 | 3D visualization / renders | التصور ثلاثي الأبعاد / الإظهار | DESIGN | NONE |
| 40 | D-04 | Interior consultation (site visit / advice) | استشارة التصميم الداخلي (زيارة موقع / مشورة) | DESIGN | NONE |
| 50 | D-05 | Furniture and décor selection (styling) | اختيار الأثاث والديكور (التنسيق) | DESIGN | NONE |
| 60 | D-06 | Kitchen design | تصميم المطابخ | DESIGN | NONE |
| 70 | D-07 | Lighting design | تصميم الإضاءة | DESIGN | NONE |
| 80 | D-08 | Landscape / outdoor design | تصميم اللاندسكيب / المساحات الخارجية | DESIGN | NONE |
| 110 | I-01 | Full fit-out (turnkey implementation) | التشطيب الكامل (تسليم مفتاح) | IMPLEMENTATION | REQUIRED |
| 120 | I-02 | Gypsum and ceiling works | أعمال الجبس والأسقف | IMPLEMENTATION | OPTIONAL |
| 130 | I-03 | Painting and wall finishes | الدهانات وتشطيبات الجدران | IMPLEMENTATION | OPTIONAL |
| 140 | I-04 | Flooring | الأرضيات | IMPLEMENTATION | OPTIONAL |
| 150 | I-05 | Joinery and carpentry (built-in units, doors) | النجارة والخزائن المدمجة والأبواب | IMPLEMENTATION | OPTIONAL |
| 160 | I-06 | Kitchen supply and installation | توريد وتركيب المطابخ | IMPLEMENTATION | REQUIRED |
| 170 | I-07 | Furniture installation and setup | تركيب وتجهيز الأثاث | IMPLEMENTATION | OPTIONAL |
| 180 | I-08 | Lighting and electrical finishing | تشطيبات الإضاءة والكهرباء | IMPLEMENTATION | OPTIONAL |

Descriptions (AR/EN) are left NULL until the client provides them.

### 4.2 Lookups (SRS §6.3)
**property_types:** APARTMENT شقة · VILLA فيلا · DUPLEX دوبلكس · FLOOR_ROOF_ANNEX دور / ملحق علوي · OFFICE مكتب ·
RETAIL_SHOP محل تجاري · RESTAURANT_CAFE مطعم / مقهى · CLINIC عيادة · HOTEL_HOSPITALITY فندق / ضيافة · OTHER أخرى.

**design_styles:** MODERN حديث · CONTEMPORARY معاصر · CLASSIC كلاسيكي · NEO_CLASSIC نيوكلاسيك · MINIMALIST
بسيط (مينيمال) · INDUSTRIAL صناعي · SCANDINAVIAN إسكندنافي · ARABIC_ISLAMIC عربي / إسلامي · NAJDI نجدي ·
HEJAZI حجازي · BOHEMIAN بوهيمي · OTHER أخرى.

**space_types:** LIVING_ROOM غرفة معيشة · MAJLIS_MEN مجلس رجال · MAJLIS_WOMEN مجلس نساء · DINING غرفة طعام ·
BEDROOM غرفة نوم · MASTER_BEDROOM غرفة نوم رئيسية · KITCHEN مطبخ · BATHROOM دورة مياه · ENTRANCE مدخل ·
OFFICE_ROOM غرفة مكتب · MAID_DRIVER_ROOM غرفة خادمة / سائق · OUTDOOR_GARDEN مساحة خارجية / حديقة · OTHER أخرى.
(The SRS "majlis (men / women)" is split into two rows so a project can list both.)

**cities (initial, admins extend):** RIYADH الرياض · JEDDAH جدة · MAKKAH مكة المكرمة · MADINAH المدينة المنورة ·
DAMMAM الدمام · KHOBAR الخبر · DHAHRAN الظهران · AL_AHSA الأحساء · JUBAIL الجبيل · TAIF الطائف · ABHA أبها ·
KHAMIS_MUSHAIT خميس مشيط · TABUK تبوك · BURAIDAH بريدة · UNAIZAH عنيزة · HAIL حائل · JAZAN جازان · NAJRAN نجران ·
AL_BAHA الباحة · YANBU ينبع · SAKAKA سكاكا · ARAR عرعر · AL_KHARJ الخرج · QATIF القطيف · HAFAR_AL_BATIN حفر الباطن.

### 4.3 Not seeded by migrations
- **First admin:** created at deployment by a one-off bootstrap command (`Platform.Api seed-admin --email ...`) that
  creates the user + `role_grants(ADMIN)` and sends an invitation email. **No password in migrations or seed code.**
  Dev/staging: a demo admin created by the same command with a password from user-secrets / environment.
- `reference_counters`: rows are created on first use.
- Dev-only demo data (clients, freelancers, projects) is a separate `DevSeeder` that never runs in production.

---

## 5. Coverage matrix

"Code: X" = enforced in application code at X (module/service), not by a table constraint.

### 5.1 Functional requirements
| ID | Tables / columns | Enforcement notes |
|---|---|---|
| FR-01 | `users.email/email_confirmed/password_hash`, `user_action_tokens(EMAIL_VERIFICATION)` | Code: Projects submit guard requires `email_confirmed` for email sign-ups |
| FR-02 | `users.mobile_e164/mobile_confirmed`, `otp_requests(SIGN_IN)` | Code: Identity OTP service (BR-23) |
| FR-03 | `external_logins` (GOOGLE/APPLE) | Code: ID-token validation |
| FR-04 | `uq_users__normalized_email`, `uq_users__mobile_e164`, `external_logins` PK, `provider_email_verified` | Code: link only on verified email/mobile |
| FR-05 | `role_grants(CLIENT)`, unique email/mobile, `trg_role_grants_client_exclusive` | Code: sign-up always grants CLIENT |
| FR-06 | `user_action_tokens(INVITATION)`, `users.invited_at`, `role_grants.granted_by` | |
| FR-07 | `user_action_tokens(PASSWORD_RESET)` | |
| FR-08 | `users.two_factor_enabled`, `otp_requests(MFA)`, `refresh_tokens.auth_methods` | Code: `AdminMfa` policy |
| FR-09 | `role_grants` (active) | Code: claims factory + per-request policy |
| FR-10 | `users.status/anonymized_at`, §3.4 | Code: deletion guard on service statuses |
| FR-11 | `users.preferred_language` | |
| FR-12 | `users`, `role_grants(FREELANCER)`, `freelancer_profiles.bio`, `freelancer_work_roles`, `freelancer_services`, `freelancer_cities` | |
| FR-13 | same + `users.status`; `audit_log` | Code: BR-22 check via `ix_service_assignments__freelancer_state` |
| FR-14 | `role_grants(ADMIN)`, `users.status` | |
| FR-15 | `users.status/status_reason` | |
| FR-16 | `users.status`, `refresh_tokens.revoked_at` | Code: sign-in refuses non-ACTIVE; revoke tokens |
| FR-17 | `v_freelancer_overview` | |
| FR-18 | Seed §4.1 | |
| FR-19 | `catalog_services` (all columns), `trg_catalog_services_guard` | |
| FR-20 | `catalog_services.is_active` | Code: only active services can be added |
| FR-21 | `property_types`, `design_styles`, `space_types`, `cities` | |
| FR-22 | `projects`, `project_spaces`, `project_styles`, `project_references`, `project_services` | |
| FR-23 | `ck_projects__submitted_required` | Code: ≥1 service at submit |
| FR-24 | `projects.status = DRAFT`; CASCADE to draft children | Code: delete only DRAFT |
| FR-25 | `projects.reference`, `project_services.reference/service_no`, `reference_counters` | §3.3 |
| FR-26 | `projects.work_started_at` | Code: edit guard |
| FR-27 | `project_services` inserted on ACTIVE project + T-01/T-02 history | Code: not on COMPLETED/CANCELLED projects |
| FR-28 | `project_services`, `delivery_rounds`, `service_status_history`, `conversations` | |
| FR-29 | `project_services.catalog_service_id` | |
| FR-30 | `linked_design_service_id` + composite FK; `project_references(CLIENT_DESIGN)` | Code: REQUIRED → link or client design at submit |
| FR-31 | nullable `linked_design_service_id` | |
| FR-32 | single FK column (≤1 design); many impl → same design allowed | |
| FR-33 | `project_services` status/freelancer/revisions; `delivery_rounds`; history; `ratings` | |
| FR-34 | `project_services.client_note` | |
| FR-35 | `ix_project_services__queue` | |
| FR-36 | `service_assignments(ADMIN_ASSIGNMENT)`, `assignment_history(OFFERED)` | Code: BR-04 eligibility |
| FR-37 | `service_assignments.decline_reason/responded_at`, T-05 history | |
| FR-38 | `v_freelancer_overview`, `ix_service_assignments__project_declines` | |
| FR-39 | `service_assignments(REASSIGNMENT).previous_freelancer_id`, T-21 history | BR-27: rounds and counters stay on the service |
| FR-40 | `service_assignments.last_reminder_at`, `ix_service_assignments__offer_reminder` | Code: Hangfire job |
| FR-41 | `service_info_requests`, `info_request_attachments`, `awaiting_return_status` | |
| FR-42 | `delivery_rounds`, `deliverables`, `files` | |
| FR-43 | `delivery_rounds.status/delivered_at`, T-13/T-15 | Code: BR-16 guard |
| FR-44 | `delivery_rounds.reviewed_*/revision_comment`, T-14/T-16 | |
| FR-45 | `revisions_used/revisions_allowed` + `ck_project_services__revisions` | Code: T-14 guard |
| FR-46 | `revisions_allowed`, `audit_log(EXTRA_REVISIONS_GRANTED)` | |
| FR-47 | `trg_deliverables_frozen` | |
| FR-48 | status `WAITING_FOR_DESIGN`, `ck_project_services__waiting_linked` | |
| FR-49 | `ix_project_services__linked_design`, `is_handover_offer`, `service_assignments(HANDOVER_OFFER)`, `triggered_by_service_id` | Code: eligibility (BR-10) |
| FR-50 | status `PENDING_CLIENT_APPROVAL`, assignment state `AWAITING_CLIENT_APPROVAL`, `client_responded_at` | |
| FR-51 | `CLIENT_DECLINED` / `DECLINED` states, T-05/T-10 | |
| FR-52 | one assignment per service | Code: batch endpoint, one transaction |
| FR-53 | `conversations` (unique project) | Code: participants from DA-02 |
| FR-54 | `chat_messages`, `chat_message_attachments`, hide columns, `trg_chat_messages_immutable`, `audit_log` | |
| FR-55 | `chat_read_markers.last_read_seq`, `chat_messages.seq` | |
| FR-56 | `uq_chat_messages__conv_seq` (fast fetch) | Code: SignalR |
| FR-57 | `outbox_messages`, `notification_dispatches`, `notifications`, `user_devices` | |
| FR-58 | `notifications.read_at`, links `project_id/project_service_id` | |
| FR-59 | `notification_preferences` (only CHAT_MESSAGES / REMINDERS) | |
| FR-60 | `users.preferred_language`, `notifications.template_key/params` | |
| FR-61 | `ratings.stars` CHECK 1..5, `comment` | |
| FR-62 | `uq_ratings__service`, `trg_ratings_immutable` | |
| FR-63 | `ratings` | Code: admin-only endpoints (OQ-5) |
| FR-64 | `ratings.comment_hidden*`, `audit_log(RATING_COMMENT_HIDDEN)` | |
| FR-65 | indexes on `projects` (client, status, city, trigram), `project_services` (status, catalog, freelancer), `service_assignments` | Code: `IAccessPolicy` filter |
| FR-66 | `service_status_history`, `assignment_history` | |
| FR-67 | partial indexes queue/pending/on-hold/revision-limit, `v_freelancer_overview` | |
| FR-68 | `ix_project_services__freelancer_status`, `ix_service_assignments__freelancer_state` | No rating (OQ-5) |
| FR-69 | `name_ar/name_en`, `preferred_language` | Code/templates: UI, email, push, SMS texts |
| FR-70 | `numeric` SAR columns, `timestamptz` UTC, E.164 CHECK | Code: Hijri/time zone display |
| FR-71 | `name_ar/name_en` on catalog and lookups; user text as typed | |

### 5.2 Business rules
| ID | Tables / columns | Enforcement notes |
|---|---|---|
| BR-01 | unique email/mobile on `users`; `trg_role_grants_client_exclusive` | Code: sign-up check, neutral error |
| BR-02 | `role_grants.granted_by` (admin) | Code: no freelancer sign-up endpoint |
| BR-03 | `freelancer_work_roles` PK + `trg_freelancer_work_roles_min_one` | Code |
| BR-04 | `freelancer_work_roles`, `freelancer_services`, `freelancer_cities`, `users.status` | Code: Assignments eligibility (city = warning) |
| BR-05 | `uq_project_services__project_catalog` | Code: ≥1 service at submit |
| BR-06 | `uq_service_assignments__one_open`, `current_freelancer_id` | |
| BR-07 | `catalog_services.is_active` | Code: Projects add-service |
| BR-08 | composite link FK (same project, DESIGN), `project_references(CLIENT_DESIGN)` | Code: submit validation |
| BR-09 | `WAITING_FOR_DESIGN` + `ck_project_services__waiting_linked` | Code: Workflow guard on T-03 |
| BR-10 | `service_assignments(HANDOVER_OFFER)`, `is_handover_offer` | Code: T-16 effects |
| BR-11 | `PENDING_CLIENT_APPROVAL`, `ck_project_services__pca_is_handover`, assignment states | Code: T-08/T-09/T-10 |
| BR-12 | `revisions_used/allowed` + CHECK | Code: T-14 guard; counter over service life |
| BR-13 | `transition_code` CHECK, status CHECKs | Code: `ServiceTransitions` table |
| BR-14 | `service_status_history.reason`, `assignment_history.reason` | Code: required-reason flag per transition |
| BR-15 | `completed_at/cancelled_at` | Code: no transition from final states |
| BR-16 | `deliverables` per `delivery_round` | Code: T-13/T-15 guard |
| BR-17 | `projects.client_id`, `service_assignments` open state | Code: `IAccessPolicy` |
| BR-18 | `service_assignments.state = WITHDRAWN`, T-21 reason | Code: write access only for open assignment |
| BR-19 | `ix_project_services__linked_design`, T-20/T-22 | Code: cancel options `cancel|unlink` |
| BR-20 | `uq_ratings__service`, `ratings.client_id` | Code: COMPLETED + owner |
| BR-21 | budget/date columns informational only | No financial tables |
| BR-22 | `ix_service_assignments__freelancer_state` | Code: deactivate guard |
| BR-23 | `users.mobile_e164` | Code: `+9665` check on OTP |
| BR-24 | `projects.status` | Code: Workflow recalculation in same transaction |
| BR-25 | T-16 actor CLIENT only in history | Code: transition table actor |
| BR-26 | single `ADMIN` role, no sub-levels | |
| BR-27 | rounds/deliverables/history keyed by `project_service_id`, `delivery_rounds.freelancer_id` | |

### 5.3 Audit requirements
| ID | Tables / columns | Notes |
|---|---|---|
| AUD-01 | `service_status_history` (from/to, actor user + role or SYSTEM, occurred_at, reason, transition_code) | |
| AUD-02 | `service_assignments` + `assignment_history` (from/to freelancer, actor, type, response + reason + time) | |
| AUD-03 | `actor_type = SYSTEM`, `trigger_event`, `triggered_by_service_id`, `ck_..._system_trigger` | |
| AUD-04 | Grants + `tg_append_only` triggers (§3.1); no purge of history tables | Retention: platform data life (5 years) |
| AUD-05 | `service_status_history.freelancer_id`, `assignment_history.to_freelancer_id` | Code: timeline filter per audience |
| AUD-06 | `audit_log` (catalog, lookups, work roles, services, cities, account status) with masked old/new values | |
| AUD-07 | `audit_log` (EXTRA_REVISIONS_GRANTED, CHAT_MESSAGE_HIDDEN, RATING_COMMENT_HIDDEN) + `ck_audit_log__reason`; hide columns on `chat_messages`/`ratings` | |
| AUD-08 | `security_events` (sign-in, OTP, reset, deletion …) | |

---

## 6. Open points for the Tech Lead / DBA

| # | Point | Proposal in this design |
|---|---|---|
| P-1 | **Nested return states.** A service can go IN_PROGRESS → AWAITING_CLIENT → ON_HOLD (T-17) → resume to AWAITING_CLIENT (T-18) → reply (T-12). A single `resume_status` loses the AWAITING_CLIENT return target. | Two columns: `resume_status` (ON_HOLD) and `awaiting_return_status` (AWAITING_CLIENT). Confirm, and update architecture §4.1. |
| P-2 | **Service status before submission.** SRS has no state for services of a draft project. | Extra value `DRAFT` (no history row, no transition id). Alternative: nullable `status`. |
| P-3 | **When the project reference is assigned.** | At draft creation (gaps from deleted drafts accepted). Alternative: at submit, with `reference` nullable while DRAFT. |
| P-4 | **BR-05 vs cancelled services.** Strict unique `(project_id, catalog_service_id)` means a cancelled D-01 cannot be requested again in the same project (BR-15 says "new service"). | Kept strict per BR-05. If PO wants re-requests, change to a partial unique `WHERE status <> 'CANCELLED'`. Needs PO. |
| P-5 | **ASP.NET Identity mapping.** `IdentityUserContext` without Identity roles; `user_claims`/`user_tokens` kept but unused; `user_name = id`. | Confirm, or implement custom `IUserStore` to drop the two tables. |
| P-6 | **Assignments model.** Tech Lead named only `assignment_history`. This design adds mutable `service_assignments` (current offer state) + append-only `assignment_history` (events), because AUD-02's "response + time" arrives later than the offer and append-only rows cannot be updated. | Confirm. |
| P-7 | **DA-02 after COMPLETED.** Does the freelancer of a completed service keep project/chat access? | Read-only access like a past freelancer (own deliverables + history), no new chat. Assignment state `COMPLETED` makes either rule possible. |
| P-8 | **Retention periods** for non-history data. | `otp_requests` 90 days, processed `outbox_messages` 30 days, `notifications` 12 months, `refresh_tokens` expiry + 7 days, `security_events` 5 years (purge only by `platform_retention`). DBA/PO to confirm with PDPL counsel. |
| P-9 | **Free text in history** (reasons, info-request questions, chat bodies, rating comments) may contain personal data typed by users; anonymization does not touch them. | Accept (history integrity, AUD-04). State it in the privacy policy. |
| P-10 | **Generated column in a composite FK** (`linked_design_type`). | Verify in the first migration; fallback = constraint trigger `trg_project_services_link_check`. |
| P-11 | **BR-01 / BR-03 triggers** (`trg_role_grants_client_exclusive`, `trg_freelancer_work_roles_min_one`). | Keep as DB safety nets in addition to code, or drop for simplicity. |
| P-12 | **Extensions and naming package.** `pg_trgm` on the chosen KSA managed PostgreSQL (Q-1); `EFCore.NamingConventions` for EF Core 10. | Check both once the provider is chosen. |
| P-13 | **Workload definition** (FR-17, FR-38). | `open_workload` = assignments in AWAITING_CLIENT_APPROVAL or ACTIVE; pending offers shown separately. |
| P-14 | **Schema per module?** | Single schema `app` + `hangfire` for Phase 1; module ownership is documented (§0.1) and checked by architecture tests. Splitting into schemas later is a rename migration. |
| P-15 | **Indexes to validate under load** (NFR-06/07): trigram search, unread counters, `v_freelancer_overview`. | DBA to review with `EXPLAIN` on generated volume (5,000 clients, 1,000 projects/month) during the build. |
| P-16 | **Architecture doc alignment.** Field names here: `linked_design_service_id`, `is_handover_offer` (DTO `isHandoverOffer`), architecture §4.3 says `is_handover`. | Use `is_handover_offer`; Tech Lead to align §4.3. |
