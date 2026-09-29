# Entity Relationship Diagram (ERD) & Domain Model

This document outlines the relational data model for **SignalDesk** targeting PostgreSQL 18.

---

## 1. Entity Relationship Diagram

```mermaid
erDiagram
    ORGANIZATIONS ||--o{ USERS : "employs"
    ORGANIZATIONS ||--o{ TEAMS : "defines"
    ORGANIZATIONS ||--o{ CUSTOMERS : "serves"
    ORGANIZATIONS ||--o{ TICKETS : "owns"
    ORGANIZATIONS ||--o{ SLA_POLICIES : "configures"
    ORGANIZATIONS ||--o{ KNOWLEDGE_ARTICLES : "publishes"
    ORGANIZATIONS ||--o{ AUDIT_LOGS : "records"

    USERS ||--o{ TEAM_MEMBERS : "belongs_to"
    TEAMS ||--o{ TEAM_MEMBERS : "contains"
    USERS ||--o{ USER_ROLES : "assigned"
    ROLES ||--o{ USER_ROLES : "grants"

    CUSTOMERS ||--o{ TICKETS : "requests"
    USERS ||--o{ ASSIGNMENTS : "assigned_to"
    TEAMS ||--o{ ASSIGNMENTS : "assigned_queue"

    TICKETS ||--o{ ASSIGNMENTS : "has_history"
    TICKETS ||--o{ TICKET_MESSAGES : "contains"
    TICKETS ||--o{ TICKET_EVENTS : "logs"
    TICKETS ||--o{ AI_RUNS : "analyzed_by"
    TICKETS }o--o| SLA_POLICIES : "governed_by"

    KNOWLEDGE_ARTICLES ||--o{ KNOWLEDGE_CHUNKS : "chunked_into"

    ORGANIZATIONS {
        uuid id PK
        varchar name
        varchar slug UK
        varchar status
        timestamp_with_time_zone created_at
        timestamp_with_time_zone updated_at
    }

    USERS {
        uuid id PK
        uuid organization_id FK
        varchar email UK
        varchar password_hash
        varchar full_name
        varchar status
        timestamp_with_time_zone created_at
        timestamp_with_time_zone updated_at
    }

    TEAMS {
        uuid id PK
        uuid organization_id FK
        varchar name
        varchar description
        timestamp_with_time_zone created_at
    }

    CUSTOMERS {
        uuid id PK
        uuid organization_id FK
        varchar email
        varchar name
        varchar company
        varchar tier
        timestamp_with_time_zone created_at
    }

    TICKETS {
        uuid id PK
        uuid organization_id FK
        bigint ticket_number
        uuid customer_id FK
        uuid assigned_agent_id FK
        uuid assigned_team_id FK
        varchar subject
        text description
        varchar status
        varchar priority
        timestamp_with_time_zone first_response_deadline
        timestamp_with_time_zone resolution_deadline
        timestamp_with_time_zone first_responded_at
        timestamp_with_time_zone resolved_at
        bytea row_version
        timestamp_with_time_zone created_at
        timestamp_with_time_zone updated_at
    }

    TICKET_MESSAGES {
        uuid id PK
        uuid ticket_id FK
        uuid organization_id FK
        uuid sender_user_id FK
        varchar sender_type
        varchar message_type
        text body
        jsonb metadata
        timestamp_with_time_zone created_at
    }

    TICKET_EVENTS {
        uuid id PK
        uuid ticket_id FK
        uuid organization_id FK
        uuid actor_id FK
        varchar event_type
        jsonb payload
        timestamp_with_time_zone created_at
    }

    AI_RUNS {
        uuid id PK
        uuid ticket_id FK
        uuid organization_id FK
        varchar run_type
        varchar model_name
        varchar model_version
        jsonb prompt_inputs
        jsonb raw_output
        jsonb parsed_output
        int token_usage_total
        int latency_ms
        varchar status
        timestamp_with_time_zone created_at
    }

    KNOWLEDGE_ARTICLES {
        uuid id PK
        uuid organization_id FK
        uuid author_id FK
        varchar title
        text content_markdown
        varchar status
        varchar category
        int version
        timestamp_with_time_zone created_at
        timestamp_with_time_zone updated_at
    }

    OUTBOX_MESSAGES {
        uuid id PK
        uuid organization_id
        varchar event_type
        varchar aggregate_type
        varchar aggregate_id
        jsonb payload
        varchar status
        int retry_count
        timestamp_with_time_zone created_at
        timestamp_with_time_zone processed_at
    }
```

---

## 2. Table Specifications & Indexes

### `tickets`
* **Primary Key**: `id` (`UUID`)
* **Tenant Scoping**: `organization_id` (`UUID`, NOT NULL, indexed)
* **Unique Sequential Display Identifier**: `(organization_id, ticket_number)` UNIQUE
* **Optimistic Concurrency**: `row_version` (`bytea` / EF Core `IsRowVersion()`)
* **Indexes**:
  * `idx_tickets_org_status_priority` ON `(organization_id, status, priority)`
  * `idx_tickets_assigned_agent` ON `(organization_id, assigned_agent_id)` WHERE `status NOT IN ('Resolved', 'Closed')`
  * `idx_tickets_sla_check` ON `(organization_id, status, first_response_deadline)` WHERE `first_responded_at IS NULL`

### `ticket_messages`
* **Primary Key**: `id` (`UUID`)
* **Foreign Keys**: `ticket_id` references `tickets(id)` ON DELETE CASCADE
* **Message Types**: `'CustomerMessage'`, `'AgentReply'`, `'InternalNote'`
* **Indexes**:
  * `idx_ticket_messages_ticket_created` ON `(ticket_id, created_at ASC)`

### `outbox_messages` (Reliable Event Dispatching)
* **Primary Key**: `id` (`UUID`)
* **Indexes**:
  * `idx_outbox_unprocessed` ON `(status, created_at ASC)` WHERE `status = 'Pending'`
