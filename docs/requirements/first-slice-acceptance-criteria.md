# Acceptance Criteria: First Vertical Slice

This document specifies the exact scope, boundaries, and acceptance criteria for the first end-to-end vertical slice of **SignalDesk** (Targeted in Phase 5).

---

## 1. Goal of the First Slice
Deliver a thin, robust, end-to-end working flow from the React frontend through the ASP.NET Core API to PostgreSQL and back:
**Create Ticket $\rightarrow$ Assign Agent $\rightarrow$ Post Agent Response $\rightarrow$ Mark Resolved.**

---

## 2. In-Scope vs Out-of-Scope

### In-Scope (Phase 5 Slice)
* **Ticket Creation**: Creating a ticket with subject, description, priority, customer email.
* **Ticket List**: Paginated and status-filtered ticket queue.
* **Ticket Assignment**: Assigning a ticket to an active user/agent.
* **Message Thread**: Viewing customer issue, posting an agent reply, and viewing timeline.
* **Resolution**: Setting status to `Resolved` with resolution details.
* **Optimistic Concurrency**: Gracefully rejecting conflicting edits using concurrency tokens.
* **Automated Tests**: Unit and integration tests covering the end-to-end flow and state transitions.

### Out-of-Scope (Deferred to Later Phases)
* Asynchronous RabbitMQ consumers (Phase 6).
* AI classification, summary cards, and response auto-drafting (Phase 7).
* Vector embedding chunking and RAG knowledge retrieval (Phase 8).
* Full-text OpenSearch indexing and SignalR websockets (Phase 9).
* Background SLA breach escalation timers (Phase 10).

---

## 3. Detailed Acceptance Criteria (Gherkin Scenarios)

### Scenario 1: Customer Ticket Ingestion
```gherkin
Feature: Ticket Creation

  Scenario: Customer successfully creates a support ticket
    Given an authenticated tenant with ID "tenant-100"
    And a valid customer with email "alex@acme.com"
    When the client posts a valid ticket creation payload:
      | Field       | Value                           |
      | Subject     | Cannot access billing portal   |
      | Description | Received 403 Forbidden error   |
      | Priority    | High                            |
    Then the response status is 201 Created
    And the response body contains a generated UUID and status "Open"
    And a corresponding TicketCreated domain audit event is recorded
```

### Scenario 2: Agent Assignment
```gherkin
Feature: Ticket Assignment

  Scenario: Support Manager assigns a ticket to an agent within the same tenant
    Given an existing ticket "ticket-1" in state "Open" for "tenant-100"
    And an active agent "Elena" belonging to "tenant-100"
    When the user requests assignment of "ticket-1" to "Elena"
    Then the response status is 200 OK
    And the ticket status is updated to "Assigned"
    And the ticket assigned agent is "Elena"
    And a TicketAssigned event is added to the ticket timeline

  Scenario: Attempting to assign a ticket to an agent from another tenant
    Given an existing ticket "ticket-1" in state "Open" for "tenant-100"
    And an agent "Bob" belonging to "tenant-200"
    When the user requests assignment of "ticket-1" to "Bob"
    Then the response status is 400 Bad Request
    And the assignment is rejected
```

### Scenario 3: Agent Response to Customer
```gherkin
Feature: Ticket Messaging

  Scenario: Agent posts a response to the customer
    Given a ticket "ticket-1" in state "Assigned"
    When agent "Elena" submits a message:
      | Content            | IsCustomerVisible |
      | Please try again   | true              |
    Then the response status is 201 Created
    And the message is stored as an AgentReply
    And the ticket status transitions to "WaitingForCustomer"
```

### Scenario 4: Resolving the Ticket
```gherkin
Feature: Ticket Resolution

  Scenario: Agent marks the ticket as resolved
    Given a ticket "ticket-1" in state "WaitingForCustomer"
    When agent "Elena" resolves the ticket with:
      | ResolutionCategory | ResolvedNotes                       |
      | PermissionsFixed   | Updated user permissions in auth DB |
    Then the response status is 200 OK
    And the ticket status transitions to "Resolved"
    And the resolution timestamp is recorded
```

### Scenario 5: Optimistic Concurrency Conflict
```gherkin
Feature: Concurrency Control

  Scenario: Two agents submit conflicting updates to the same ticket
    Given ticket "ticket-1" with current version "1"
    When Agent A submits a status change with version "1"
    And Agent B concurrently submits a status change with version "1"
    Then Agent A's request succeeds with version "2"
    And Agent B's request fails with HTTP 409 Conflict
    And the response indicates a concurrency collision requiring state reload
```
