# Assumptions & Open Questions

This document captures business assumptions, technical trade-offs, and open questions identified during **Phase 1: Product Discovery**.

---

## 1. Documented Assumptions

### A-1: SLA Pausing during Customer Await
* **Assumption**: When a ticket enters `WaitingForCustomer`, the First Response SLA is considered fulfilled. If an overall Resolution SLA applies, the clock is paused until the customer replies to avoid penalizing agents for external customer delays.
* **Impact**: The SLA engine must track accumulated paused time in minutes rather than relying solely on a fixed static deadline.

### A-2: Automated Ticket Closure Window
* **Assumption**: A ticket in `Resolved` state is automatically transitioned to `Closed` after a configurable window (default: 48 hours) if no further correspondence occurs.
* **Impact**: Once `Closed`, a ticket is immutable. Any new customer inquiry generates a fresh ticket with a `ParentTicketId` association.

### A-3: Human-in-the-Loop AI Model
* **Assumption**: The AI pipeline provides response suggestions and metadata classification, but **never automatically dispatches messages directly to customers** in the MVP.
* **Impact**: Avoids autonomous hallucinations impacting end customers. An agent must click review/approve.

### A-4: Single Active Assignment
* **Assumption**: A ticket can be assigned to at most one specific Agent user and one primary Team queue at any given time.
* **Impact**: Simplifies ownership, concurrency, and workload calculations.

### A-5: Tenant Scope Derivation
* **Assumption**: Client applications (web frontend, external integrations) never supply `tenant_id` in request payloads or URL parameters as an authorization boundary. The tenant ID is always resolved from validated JWT claims server-side.
* **Impact**: Eliminates Insecure Direct Object Reference (IDOR) multi-tenancy vulnerabilities.

### A-6: Customer Ingestion & Email Channel Strategy
* **Assumption**: Customers interact via a clean web form/portal link in MVP (Phases 1-5), expanding to transactional email relay (SendGrid/SES) in Phase 10. Customer email replies reference a deterministic ticket header/token (`[SD-{TicketNumber}]`) to match incoming messages to active tickets.
* **Impact**: Decouples MVP delivery from external SMTP mail server dependencies while maintaining exact API message parity.

---

## 2. Open Questions & Decision Log

| # | Question / Decision Area | Context / Options | Current Recommendation | Status |
| :- | :--- | :--- | :--- | :--- |
| **Q-1** | Customer Identity Management | Should customers be managed as separate user accounts in Identity, or lightweight records inside the tenant? | Store customers as lightweight tenant-scoped entity records (`Customers`) with email and metadata. External portal authentication can be layered later. | **Decided** |
| **Q-2** | Concurrency Strategy | Use optimistic concurrency (HTTP `ETag` / `If-Match` with database `RowVersion`) or pessimistic entity locking? | Optimistic concurrency via `RowVersion` and standard HTTP `409 Conflict`. Support agents rarely collide, and pessimistic locks risk orphan locks if browsers disconnect. | **Decided** |
| **Q-3** | Internal Notes Visibility | Are internal notes stored in the same `TicketMessages` table or separate? | Single `TicketMessages` table with an enum `MessageType: [CustomerMessage, AgentReply, InternalNote]` and strict serializer exclusion for customer endpoints. | **Decided** |
| **Q-4** | Deleted Entities | Should deletion of tickets or messages be supported? | Soft delete or archive only for tickets; messages and audit logs are strictly append-only and never deleted. | **Decided** |
