# Product Requirements Document (PRD)

## 1. Product Vision & Goals

**SignalDesk** is an enterprise-grade, AI-powered customer support operations platform designed to streamline incident triage, accelerate time-to-resolution, enforce rigorous SLA compliance, and provide grounded AI response drafting with complete human oversight.

### Key Objectives
* **Sub-second Operational Speed**: Deliver instantaneous ticket updates, low-latency queues, and immediate notifications.
* **Rock-Solid Reliability**: Transactional consistency with PostgreSQL; failures in external systems (AI providers, search engines) never compromise primary ticket workflows.
* **Deterministic Multi-Tenancy**: Zero leakage of sensitive customer or ticket data across organizational boundaries.
* **Auditable AI**: Complete traceability of AI suggestions, model parameters, confidence scores, and user overrides.

---

## 2. Functional Requirements

### 2.1 Multi-Tenancy & Role-Based Access Control (RBAC)
* **FR-1.1**: The system must enforce multi-tenant logical partitioning on all data models.
* **FR-1.2**: Support three primary organizational roles: `Organization Admin`, `Support Manager`, and `Support Agent`.
* **FR-1.3**: Team management allows creating functional queues (e.g., Billing, Infrastructure, Tier 1).
* **FR-1.4**: All API requests must derive tenant context from the authenticated user token (never client-supplied parameters).

### 2.2 Ticket Lifecycle & Ingestion Channels
* **FR-2.1 Ingestion Channels**: Support ticket creation through three distinct channels:
  * **Customer Portal / Web Form**: Direct submission by customer with email, subject, description, priority, and attachments.
  * **Direct API / In-App SDK**: Programmatic submission by client SaaS applications (e.g. "Report Bug" modal in product).
  * **Email Inbound Gateway**: Parsing inbound emails sent to `support@{tenant}.com` via webhook adapter.
* **FR-2.2 Bidirectional Conversation Flow**:
  * Support Agents work exclusively inside the SignalDesk web application.
  * Customers receive notification emails with the agent's reply and a secure ticket link.
  * Customer replies (via email response or customer portal) automatically append to the ticket timeline.
* **FR-2.3 Conversation Entry Types**: Support three types of conversation entries:
  * `CustomerMessage`: Incoming message from the requester (portal or email).
  * `AgentReply`: Outbound reply visible to customer (triggers outbound email).
  * `InternalNote`: Private note visible only to authenticated tenant staff.
* **FR-2.4 Lifecycle Transitions**: Enforce the state transition rules defined in `ticket-lifecycle.md`.
* **FR-2.5 Optimistic Concurrency**: Optimistic concurrency tokens (`RowVersion`) on tickets to reject conflicting simultaneous edits.

### 2.3 SLA & Escalation Engine
* **FR-3.1**: Compute SLA target timestamps on ticket creation based on tenant policy matrix (Priority $\times$ Customer Tier).
* **FR-3.2**: Track two distinct SLA metrics:
  * `FirstResponseTime`: Time until an agent submits the first customer-visible reply.
  * `ResolutionTime`: Time until the ticket reaches `Resolved` status.
* **FR-3.3**: Server-side periodic evaluation flags tickets approaching breach (`SLARiskDetected`) and breached tickets (`SLABreached`).

### 2.4 AI Pipeline & Grounded Knowledge Assistance
* **FR-4.1**: Asynchronously analyze incoming tickets to extract category, sentiment, and key entities.
* **FR-4.2**: Retrieve relevant published knowledge articles using hybrid/vector search.
* **FR-4.3**: Generate contextually grounded draft responses for the agent with source citations.
* **FR-4.4**: Require explicit human agent confirmation or modification before any AI-generated draft is dispatched to a customer.
* **FR-4.5**: Capture every AI run in an immutable `AIRun` record for cost, token, and accuracy evaluation.

### 2.5 Real-Time Operations & Push Updates
* **FR-5.1**: Broadcast live ticket updates, status changes, assignments, and incoming messages to active browser sessions using SignalR.
* **FR-5.2**: Restrict SignalR groups to authorized tenant users and ticket participants.

### 2.6 Full-Text & Semantic Search
* **FR-6.1**: Index tickets, messages, and knowledge base articles in OpenSearch for fast full-text querying, filtering by status, team, priority, and date range.

---

## 3. Non-Functional Requirements (NFRs)

### 3.1 Performance & Latency
* **NFR-1**: API response times for standard read/write ticket endpoints must be under **150ms** (p95) excluding cold starts.
* **NFR-2**: Real-time SignalR notifications delivered to connected clients within **500ms** of the initiating transaction commit.
* **NFR-3**: Asynchronous background jobs (AI extraction, SLA checks) must not block HTTP request/response pipelines.

### 3.2 Data Integrity & Fault Tolerance
* **NFR-4**: PostgreSQL is the sole transactional source of truth. OpenSearch and Redis are rebuildable projection stores.
* **NFR-5**: Message brokers (RabbitMQ) must employ at-least-once delivery with idempotent consumer handling and dead-letter queues.
* **NFR-6**: Graceful degradation: An outage in OpenAI / OpenSearch / Redis must allow agents to continue viewing and responding to tickets.

### 3.3 Security & Compliance
* **NFR-7**: Authentication via standard JSON Web Tokens (JWT) with secure claims validation.
* **NFR-8**: Strict authorization checks at the application service boundary.
* **NFR-9**: Zero credentials or API keys stored in source control; all secrets injected via environment variables or secret vaults.

---

## 4. MVP Scope vs. Later Phases

```
┌────────────────────────────────────────────────────────────────────────┐
│ Phase 1-5: Core MVP Foundation                                         │
│ • Multi-tenant boundaries & authentication                              │
│ • Ticket CRUD, status machine, assignments & message history           │
│ • Relational PostgreSQL persistence with EF Core migrations            │
│ • React + TypeScript Agent Workspace UI                                │
│ • Optimistic concurrency control & comprehensive unit/integration tests │
└──────────────────────────────────┬─────────────────────────────────────┘
                                   │
                                   ▼
┌────────────────────────────────────────────────────────────────────────┐
│ Phase 6-10: Distributed Event-Driven & AI Enhancement                  │
│ • RabbitMQ event streaming & dead-letter queue recovery                │
│ • Asynchronous AI triage, classification, and drafting pipeline        │
│ • Knowledge Base management with vector embeddings & RAG               │
│ • OpenSearch full-text/semantic search & SignalR live updates          │
│ • SLA policy evaluation background worker & real-time alerts           │
└──────────────────────────────────┬─────────────────────────────────────┘
                                   │
                                   ▼
┌────────────────────────────────────────────────────────────────────────┐
│ Phase 11-15: Production Hardening, Observability & Scale               │
│ • OpenTelemetry tracing, Serilog structured logs & Prometheus metrics  │
│ • Threat modeling, rate limiting & security hardening                  │
│ • Automated Playwright E2E suites & failure injection drills           │
│ • Containerized CI/CD pipelines & production runbooks                  │
└────────────────────────────────────────────────────────────────────────┘
```
