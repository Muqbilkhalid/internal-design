<!-- Part 7 of 9 of erd.md (database/erd.md). Contents: ../erd.md -->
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

