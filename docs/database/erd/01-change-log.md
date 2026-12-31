<!-- Part 1 of 9 of erd.md (database/erd.md). Contents: ../erd.md -->
## Change log

### v1.4 (2026-12-29): p11 M1 (CR-2/CR-3), migrations `P11PlatformSettingsAndLocks` … `P11LockChecks`
| Ref | Change |
|---|---|
| p11 t1 | New single-row table `app.platform_settings` (SMS + code-lock settings, no credentials). `users` + `consecutive_failed_codes`, `locked_until`, `locked_at`, `lock_reason` + partial index `ix_users__locked_until`. Details in part 04, §2.1a |
| p11 t2/t4 | Enum lists: `audit_log.entity_type` + `PLATFORM_SETTINGS`; `refresh_tokens.revoked_reason` + `LOCKED` |
| p11 t3 | `user_action_tokens` + `max_attempts smallint NOT NULL DEFAULT 3` (CHECK 1–10) |
| P11-DB-1 | `REVOKE ALL` on `platform_settings` before its GRANTs: `dsr_app` has SELECT/INSERT/UPDATE only, even on a fresh database |
| P11-DB-6/7 | `dsr_retention` has no access to `platform_settings`. Two CHECKs on `users`: `ck_users__lock_reason_with_lock`, `ck_users__lock_times_order` (added NOT VALID + VALIDATE) |
| Review | `docs/database/reviews/2026-12-29-p11-m1.md` (approve with conditions) |

### v1.3 (2026-12-19): P3 M1 DBA review fixes, migration `20261219030000_P3M1Fixes`
| Ref | Change |
|---|---|
| P3M1-2 | `ck_users__normalized_email_upper` (`normalized_email = upper(normalized_email)`) and `ck_users__email_pair` (`(email IS NULL) = (normalized_email IS NULL)`): the unique email index is case-insensitive by construction. Integration tests: `A@x.com` then `a@X.com` returns 409. The same check on `normalized_user_name` was not added (`user_name` is the user id; seeds and tests use lower case). |
| P3M1-3 a, b | Code, not schema: `DeleteAccountAsync` now also clears `notification_dispatches.last_error`, `refresh_tokens.created_ip` and `consents.ip` of the deleted user. (c) `security_events.ip/user_agent` (12-month security log) and (d) uploaded files and chat text (retention policy) stay on purpose: to be stated in the privacy notice. |
| P3M1-4 | **Decision (assumption, SRS silent):** several logins of the same provider per user are allowed. No `(user_id, login_provider)` unique index; the PK `(login_provider, provider_key)` keeps one provider account on one user. The service still refuses a second account of a provider until the first is unlinked (application rule, unchanged). |
| P3M1-5 a, b | `ix_otp_requests__user` dropped (prefix of `ix_otp_requests__user_purpose_created`); `REVOKE DELETE ON app.users FROM dsr_app` (users are anonymized, never deleted). (c) unchanged. |
| P3M1-1 | Not in this migration (Minor, DBA said B1): consents append-only trigger and REVOKE are open, because P3M1-3b updates `consents.ip`; decide whether to keep the IP as consent evidence or allow only that column. |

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
| DBA-1 (finish) | `tg_append_only` rewritten: `pg_has_role`, flag, age from `retention_policies` by policy key (fail closed); retention branch on chat/ratings/deliverables triggers; purge procedure `app.purge_project` with fixed delete order moved to its own section | §3.1, §3.6 |
| DBA-4, DBA-5, DBA-6 (finish) | Outbox claim/poll SQL, Arabic search section (function fixed: `ة → ه` was mapped to itself in the DBA draft), composite-FK table incl. 3-column unique for `current_assignment_id` and P-10 fallback | §3.7, §3.8, §3.9 (new part 10) |
| §5 / §6 | BR-05, AUD-04, P-4, P-8 rows updated; §6.0 status table (closed vs open); new open points P-17 (ratings vs purge), P-18 (self-transition CHECK) | §5, §6 |
| Versions | Every section is now v1.1 (no v0.9 content left); `normalize_search` fix is the only deviation from the DBA's SQL | all |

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
        text purpose "SIGN_IN|MFA|VERIFY_MOBILE|REAUTH"
        text channel "SMS|EMAIL"
        varchar destination
        bytea code_hash
        smallint attempts
        timestamptz expires_at
        timestamptz consumed_at
        text first_factor "nullable, MFA only: pwd|otp|google|apple (B1 M1 t2)"
        text client_type "nullable, MFA only: WEB|MOBILE (B1 M1 t2)"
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

