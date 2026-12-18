<!-- Part 2 of 9 of erd.md (database/erd.md). Contents: ../erd.md -->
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

