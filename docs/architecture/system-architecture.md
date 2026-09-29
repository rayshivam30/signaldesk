# System Architecture & Bounded Contexts

## 1. High-Level System Architecture

SignalDesk is designed as a **Modular Monolith** with decoupled background workers. PostgreSQL acts as the single transactional source of truth, while Redis, RabbitMQ, and OpenSearch serve specialized roles for caching, asynchronous integration, and full-text/semantic search.

```mermaid
flowchart TB
    subgraph ClientLayer["Clients"]
        AgentApp["Agent & Admin Console (React + Vite)"]
        PortalApp["Customer Portal / Webhook Ingestion"]
    end

    subgraph ApiGateway["ASP.NET Core Modular Monolith"]
        ApiBoundary["REST API & SignalR Hubs"]
        
        subgraph Modules["Domain Bounded Contexts"]
            IdentityCtx["Identity & Auth"]
            OrgCtx["Organizations & Teams"]
            TicketCtx["Ticketing Core"]
            KnowledgeCtx["Knowledge Base"]
            SlaCtx["SLA & Policies"]
            AuditCtx["Audit & Activity"]
            AnalyticsCtx["Analytics & Reporting"]
        end
    end

    subgraph AsyncInfra["Event Bus & Storage"]
        Postgres[(PostgreSQL 18<br/>Transactional Store)]
        Redis[(Redis 8<br/>Cache & PubSub)]
        RabbitMQ[(RabbitMQ 4<br/>Message Broker)]
    end

    subgraph BackgroundWorkers["Background Worker Services"]
        AiWorker["AI Processing Worker"]
        SlaWorker["SLA Monitor Worker"]
        NotificationWorker["Notification Worker"]
        SearchWorker["OpenSearch Indexer"]
    end

    subgraph ExternalServices["External Integrations"]
        LLM["LLM Provider (OpenAI / Claude API)"]
        OpenSearch[(OpenSearch 3<br/>Search & Vector Store)]
        EmailService["Transactional Email (SMTP / SES)"]
    end

    AgentApp -->|HTTPS / WSS| ApiBoundary
    PortalApp -->|HTTPS| ApiBoundary

    ApiBoundary --> Modules
    Modules -->|Read/Write| Postgres
    Modules -->|Cache/Tokens| Redis
    Modules -->|Publish Events| RabbitMQ

    RabbitMQ -->|TicketCreated| AiWorker
    RabbitMQ -->|SLARisk / SLABreached| NotificationWorker
    RabbitMQ -->|Ticket & Knowledge Events| SearchWorker
    SlaWorker -->|Poll Active Deadlines| Postgres

    AiWorker -->|Inference & Embeddings| LLM
    AiWorker -->|Save AI Run| Postgres
    SearchWorker -->|Index Documents| OpenSearch
    NotificationWorker -->|Dispatch Email| EmailService
    NotificationWorker -->|Realtime SignalR| ApiBoundary
```

---

## 2. Bounded Contexts & Ownership

| Bounded Context | Core Responsibility | Key Entities / Aggregates | Inter-Context Communication |
| :--- | :--- | :--- | :--- |
| **1. Identity & Tenancy** | Authentication, password verification, JWT issuance, role policies, tenant boundaries. | `Organization`, `User`, `Role`, `UserRole`, `Team` | Provides validated authenticated identity and tenant context to protected requests. |
| **2. Ticketing Core** | Ticket ingestion, conversation timeline, assignment, state machine, tags. | `Ticket`, `TicketMessage`, `TicketEvent`, `Assignment`, `Customer` | Publishes `TicketCreated`, `TicketAssigned`, `TicketMessageAdded`, `TicketStatusChanged`. |
| **3. Knowledge Base** | Article authoring, categories, approval status, document chunking. | `KnowledgeArticle`, `KnowledgeChunk` | Publishes `KnowledgeArticlePublished`, `KnowledgeArticleUpdated`. |
| **4. AI Pipeline** | Asynchronous intent triage, category detection, sentiment scoring, draft suggestions. | `AIRun`, `AIModelVersion`, `AITemplate` | Subscribes to `TicketCreated`; publishes `AIAnalysisCompleted`. |
| **5. SLA & Escalation** | Target calculations, periodic deadline checks, breach flags, manager alerts. | `SLAPolicy`, `SLARule`, `SLATargetInstance` | Evaluates active tickets; publishes `SLARiskDetected`, `SLABreached`. |
| **6. Notifications** | Delivering multi-channel messages (SignalR live events, outbound customer emails). | `Notification`, `NotificationPreference` | Subscribes to ticket and SLA events; coordinates push & email. |
| **7. Audit & Compliance** | Immutable append-only log of security, authentication, and critical ticket events. | `AuditLog` | Synchronously recorded or subscribed via outbox events. |
| **8. Search & Retrieval** | Hybrid keyword (BM25) and semantic vector search over tickets and articles. | OpenSearch index projections (`idx-tickets`, `idx-knowledge`) | Projections maintained asynchronously via background consumer. |
| **9. Analytics & Reporting** | Operational dashboards and tenant-scoped aggregate metrics for workload, SLA performance, and resolution outcomes. | Read models / reporting projections (no transactional ownership) | Consumes committed ticket, assignment, and SLA events; reads projections and never becomes a source of truth. |

---

## 3. Resilience & Failure Strategies

| Failure Scenario | Immediate System Impact | Recovery / Mitigation Strategy |
| :--- | :--- | :--- |
| **PostgreSQL Outage** | Application cannot commit writes. | Healthcheck returns unhealthy (`503 Service Unavailable`). Auto-failover with container restart or replica promotion. |
| **RabbitMQ Down** | Outbox cannot dispatch messages to queues. | Monolith commits business data and event records to the **Outbox Table** in Postgres within the same local transaction. When RabbitMQ recovers, the outbox publisher resumes. |
| **AI Provider Outage / Rate Limit** | AI triage and response drafts fail. | Bounded exponential retry (3 attempts). If still failing, ticket proceeds cleanly with `ai_analysis_status = Failed`. Core ticket workflows never halt. |
| **Redis Cache Eviction / Crash** | Cache misses on sessions or permissions. | Fallback directly to PostgreSQL queries. Cache is repopulated lazily upon recovery. |
| **OpenSearch Unavailable** | Search queries and vector retrieval fail. | Search endpoint falls back to PostgreSQL `ILIKE` / Full-Text Search. Indexing queue holds unindexed document events until OpenSearch responds. |
