<!-- Part 3 of 9 of erd.md (database/erd.md). Contents: ../erd.md -->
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

