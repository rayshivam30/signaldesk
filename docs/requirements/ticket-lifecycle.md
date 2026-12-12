# Ticket Lifecycle & Ubiquitous Language

This document defines the formal domain vocabulary, ticket status lifecycle, state machine transitions, invariants, and side-effects for **SignalDesk**.

---

## 1. Ubiquitous Language (Domain Glossary)

| Term | Definition |
| :--- | :--- |
| **Organization (Tenant)** | Top-level isolation boundary representing a customer company utilizing SignalDesk. All operational data is strictly scoped to an Organization. |
| **User** | An authenticated human operating within SignalDesk (Admin, Manager, or Agent) belonging to an Organization. |
| **Team** | A logical grouping of Users within an Organization (e.g., "Tier 1 Support", "Billing", "Escalations") assigned to ticket queues. |
| **Customer (Requester)** | The external person or organization reporting an issue or asking for support. |
| **Ticket** | The primary operational entity representing an inquiry, incident, or problem requiring resolution. |
| **Ticket Message** | An immutable chronological entry in a ticket conversation. Can be `CustomerMessage`, `AgentReply`, or `InternalNote`. |
| **Ticket Event** | An immutable chronological audit record tracking lifecycle events (e.g., created, assigned, priority changed, SLA breached). |
| **Assignment** | A relationship binding a Ticket to a designated Team and/or specific Agent User. |
| **SLA Policy** | Configurable agreement rules defining target times for `FirstResponseTime` and `ResolutionTime` based on ticket priority and customer tier. |
| **AI Run** | An immutable audit record of an AI analysis or response drafting invocation, storing inputs, model version, outputs, token usage, and latency. |

---

## 2. Ticket State Machine

```mermaid
stateDiagram-v2
    [*] --> Open: Customer Submits Ticket (TicketCreated)
    
    Open --> Assigned: Manager/Routing assigns Agent/Team (TicketAssigned)
    Open --> InProgress: Agent claims ticket directly
    
    Assigned --> InProgress: Agent opens / starts working ticket
    
    InProgress --> WaitingForCustomer: Agent posts reply requiring customer info
    WaitingForCustomer --> InProgress: Customer responds (TicketMessageAdded)
    
    InProgress --> Escalated: Manager or SLA triggers escalation
    Escalated --> InProgress: Escalation accepted / resolved by specialist
    
    WaitingForCustomer --> Resolved: Agent confirms resolution
    InProgress --> Resolved: Agent resolves issue (Resolution note added)
    Escalated --> Resolved: Specialist resolves issue
    
    Resolved --> InProgress: Customer replies or staff reopen within window
    Resolved --> Closed: Automated close timer expires (e.g., 48 hours) or Admin closes
    
    Closed --> [*]
```

---

## 3. State Transition Matrix & Invariants

| Source State | Event / Action | Target State | Guards / Invariants | Side Effects |
| :--- | :--- | :--- | :--- | :--- |
| **None** | `CreateTicket` | `Open` | Valid customer, valid tenant, non-empty subject. | Emit `TicketCreated`, compute SLA deadlines, queue AI analysis. |
| `Open` | `AssignTicket` | `Assigned` | Target agent/team belongs to the same tenant. | Emit `TicketAssigned`, notify agent/team. |
| `Open` / `Assigned` | `StartWork` | `InProgress` | Caller must be assigned agent or team member. | Emit `TicketStatusChanged`, update active status. |
| `InProgress` | `ReplyToCustomer` | `WaitingForCustomer` | Message body non-empty, marked customer-visible. | Emit `TicketMessageAdded`, emit `TicketStatusChanged`, pause SLA response clock. |
| `WaitingForCustomer`| `CustomerReply` | `InProgress` | Message from customer requester. | Emit `TicketMessageAdded`, emit `TicketStatusChanged`, resume/reset SLA clock. |
| `InProgress` | `Escalate` | `Escalated` | Must provide escalation reason. | Emit `TicketStatusChanged`, emit `TicketEscalated`, notify Support Manager. |
| `InProgress` / `Escalated` / `WaitingForCustomer` | `ResolveTicket` | `Resolved` | Must provide resolution summary and category. | Emit `TicketStatusChanged`, stop resolution SLA clock, start auto-close timer. |
| `Resolved` | `ReopenTicket` | `InProgress` | Reopening allowed within configured window (e.g., 48h). | Emit `TicketStatusChanged`, restart SLA evaluation. |
| `Resolved` | `AutoCloseTimer` / `CloseTicket` | `Closed` | Ticket in `Resolved` state > 48h without customer objection. | Emit `TicketStatusChanged` (`Closed`). Immutability lock applied to content. |

---

## 4. Operational Invariants & Rules

1. **Tenant Isolation**: Every query, command, and domain event must validate that all referenced entities (Ticket, User, Team, Customer) belong to the identical `TenantId`.
2. **Immutability of Audit Trails**: `TicketMessages` and `TicketEvents` can never be updated or hard-deleted. Corrections are appended as subsequent events or messages.
3. **Optimistic Concurrency**: Every Ticket entity carries a concurrency token (`RowVersion`). Updates must match the current version to prevent silent overwrites.
4. **Independent AI Processing**: State transitions do not depend on synchronous AI execution. If an AI call fails, the state transition completes successfully regardless.
