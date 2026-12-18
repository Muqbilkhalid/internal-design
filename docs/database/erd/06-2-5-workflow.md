<!-- Part 6 of 9 of erd.md (database/erd.md). Contents: ../erd.md -->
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

