# Personas and User Journeys

This document defines the primary user personas, their goals, motivations, permissions, and end-to-end user journeys for **SignalDesk**.

---

## 1. User Personas

### Persona 1: Sarah — The Organization Administrator
* **Role**: IT / Operations Director
* **Context**: Oversees the platform setup, organizational hierarchy, compliance, and user management across business units.
* **Goals**:
  * Ensure strict multi-tenant data boundaries and audit compliance.
  * Rapidly configure teams, roles, business hours, and operational policies.
  * Guarantee high platform availability and zero unauthorized access.
* **Pain Points**:
  * Complex, opaque permission systems.
  * Inability to audit security-critical actions (role changes, data exports).
  * Slow onboarding and fragile integration configurations.

### Persona 2: Marcus — The Support Manager
* **Role**: Customer Support Team Lead
* **Context**: Responsible for team throughput, SLA adherence, ticket backlog triage, and overall customer satisfaction.
* **Goals**:
  * Real-time visibility into incoming ticket volume, team capacity, and SLA risks.
  * Automated and balanced ticket assignment across team members.
  * Rapid intervention when tickets are at risk of SLA breach or customer escalation.
* **Pain Points**:
  * Blind spots where urgent tickets languish unassigned.
  * Lack of early warnings before SLA breaches occur.
  * Manually reassigning tickets when agents are overloaded.

### Persona 3: Elena — The Support Agent
* **Role**: Senior Customer Support Engineer
* **Context**: Handles dozens of complex technical and operational tickets daily across multiple customers.
* **Goals**:
  * Quickly understand the customer's problem without reading long historical threads.
  * Access accurate internal documentation and suggested solutions effortlessly.
  * Draft concise, empathetic, and technically accurate responses with minimal repetitive typing.
  * Resolve tickets quickly with clear audit history.
* **Pain Points**:
  * Searching through fragmented documentation and outdated wikis.
  * Clunky ticket editors that lose drafted text or suffer from race conditions.
  * Repetitive manual tagging, prioritization, and status changes.

### Persona 4: Alex — The Customer / Requester
* **Role**: Client End-User / Requester
* **Context**: Experiences an issue or service disruption and needs prompt, reliable assistance.
* **Goals**:
  * Submit issues effortlessly via email or customer portal.
  * Receive immediate acknowledgement with a reference ticket identifier.
  * Receive transparent status updates and timely, accurate resolution.
* **Pain Points**:
  * Black-hole ticketing systems with no progress feedback.
  * Having to repeatedly explain the same problem to different agents.

---

## 2. Core User Journeys

### Journey 1: Customer Ticket Ingestion & Automated Triage (Happy Path)
1. **Alex (Customer)** submits an issue report via the customer endpoint (subject, description, priority expectation).
2. **SignalDesk System**:
   * Validates tenant and customer identity.
   * Generates a new ticket in the `Open` state.
   * Emits a `TicketCreated` integration event.
   * Evaluates organization SLA policies and computes initial response/resolution deadlines.
   * Triggers asynchronous AI classification (intent, category, sentiment, and recommended urgency).
3. **Elena (Agent) / Marcus (Manager)**:
   * Real-time notification appears on the dashboard with category tags and priority level.
   * Ticket is routed to the designated team queue.

### Journey 2: Agent Working & Resolving a Ticket with AI Assistance
1. **Elena (Agent)** views the unassigned queue in the agent console.
2. Elena assigns the ticket to herself (or automated routing assigns it to Elena). State transitions from `Open` to `Assigned` (and `InProgress`).
3. Elena opens the ticket detail view:
   * Customer history and metadata are visible in the sidebar.
   * The AI Worker has pre-computed an AI Analysis card containing:
     * 2-bullet summary of the issue.
     * Detected product category and sentiment.
     * Retrieved knowledge base references.
     * A proposed response draft.
4. Elena reviews the AI-generated draft:
   * Adjusts the tone and adds specific customer account references.
   * Clicks **Send Response & Await Customer**.
5. The system records the message, updates the ticket state to `WaitingForCustomer`, halts the customer response SLA clock, and dispatches the notification to Alex.
6. Alex replies confirming the resolution. State reverts to `InProgress`.
7. Elena clicks **Resolve Ticket**, specifying resolution category and notes. State transitions to `Resolved`.
8. Alex receives a resolution confirmation. If no further reply is made within 48 hours, the ticket automatically moves to `Closed`.

### Journey 3: SLA Risk Detection & Manager Escalation
1. A ticket assigned to a junior agent remains unanswered as the First Response SLA deadline approaches (e.g., 15 minutes remaining).
2. The **SLA Background Worker** detects the impending threshold breach:
   * Emits `SLARiskDetected`.
   * Adds an operational tag `sla-at-risk` to the ticket.
3. **Marcus (Manager)** receives a high-priority dashboard alert and real-time notification via SignalR.
4. Marcus opens the SLA Monitoring view, inspects agent workload, and reassigns the ticket to Elena for immediate response.
5. Elena receives a push notification, answers the customer within 8 minutes, clearing the SLA risk flag.

---

## 3. Journey Edge Cases & Failure Modes

| Edge Case | Behavior / Mitigation |
| :--- | :--- |
| **Concurrent Agent Updates** | If Agent A and Agent B modify ticket status or assignment simultaneously, optimistic concurrency (`RowVersion`) rejects the second write with an explicit `409 Conflict` and prompts for reload. |
| **AI Gateway Timeout / Outage** | Core ticket creation and assignment **never** block on AI. If the AI service times out or errors, the ticket is flagged with `ai_status: unavailable`, and the agent proceeds manually without degradation of core functionality. |
| **Customer Reply on Closed Ticket** | If a customer sends a message on a ticket in `Closed` status, a new linked ticket is generated with a back-reference to the original ticket ID. |
| **Customer Reply on Resolved Ticket** | Ticket automatically transitions back to `InProgress`, reactivating SLA tracking. |
