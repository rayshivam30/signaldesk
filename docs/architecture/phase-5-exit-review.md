# Phase 5 — Ticketing Core Exit Review

Reviewed against `SignalDesk_Production_Roadmap.pdf` on 2026-10-04.

## Exit Criteria

- [x] Full ticket lifecycle is implemented. All state transitions defined in `ticket-lifecycle.md` are enforced by dedicated commands with guard invariants.
- [x] Customers and Teams are manageable via API. Ticket creation requires an existing Customer; Customers and Teams can be created by authorized users.
- [x] Optimistic concurrency is active. `Ticket.Version` maps to the PostgreSQL `xmin` row-version column; concurrent updates are rejected at the database level.
- [x] Conversation model is complete. `AgentReply`, `InternalNote`, and `CustomerMessage` entry types are supported. Adding a message drives automatic status transitions.
- [x] Ticket-specific tests validate state machine transitions, guard invariants, and side effects. All 44 tests pass.

## Implemented

### Ticket State Machine — Commands

| Command | Transition | Guard |
| :--- | :--- | :--- |
| `CreateTicketCommand` | → Open | Valid customer in tenant, non-empty subject |
| `AssignTicketCommand` | Open / Assigned / InProgress → Assigned | Target agent and team must belong to same tenant; ticket must not be Resolved or Closed |
| `StartWorkCommand` | Open / Assigned → InProgress | Ticket must be Open or Assigned |
| `AddTicketMessageCommand` | InProgress → WaitingForCustomer (AgentReply); WaitingForCustomer → InProgress (CustomerMessage) | Ticket must not be Closed |
| `EscalateTicketCommand` | InProgress → Escalated | Ticket must be InProgress; reason required |
| `ResolveTicketCommand` | InProgress / Escalated → Resolved | Ticket must not already be Resolved or Closed; resolution category and notes required |
| `ReopenTicketCommand` | Resolved → InProgress | Ticket must be Resolved; within 48-hour reopen window |

### Queries

- `GetTicketsQuery` — paginated, filterable by status, priority, assigned agent
- `GetTicketByIdQuery` — single ticket with customer, agent, and team navigation
- `GetTicketMessagesQuery` — ordered conversation timeline for a ticket

### Customer Management

- `POST /api/v1/customers` — create a customer record (requires TicketAssignment policy: Admin or Manager)
- `GET /api/v1/customers` — paginated list with optional email search (all SupportStaff)

### Team Management

- `POST /api/v1/teams` — create a support team (requires OrganizationAdmin)
- `GET /api/v1/teams` — list all teams in the organization

### Ticket Endpoints

| Method | Route | Description |
| :--- | :--- | :--- |
| GET | `/api/v1/tickets` | List tickets (paged, filtered) |
| GET | `/api/v1/tickets/{id}` | Get ticket by ID |
| GET | `/api/v1/tickets/{id}/messages` | Get ticket message timeline |
| POST | `/api/v1/tickets` | Create ticket |
| PUT | `/api/v1/tickets/{id}/assignment` | Assign agent / team |
| POST | `/api/v1/tickets/{id}/start` | Start work (Open/Assigned → InProgress) |
| POST | `/api/v1/tickets/{id}/messages` | Add AgentReply or InternalNote |
| POST | `/api/v1/tickets/{id}/escalate` | Escalate (InProgress → Escalated) |
| POST | `/api/v1/tickets/{id}/resolve` | Resolve ticket |
| POST | `/api/v1/tickets/{id}/reopen` | Reopen within 48-hour window |

### Invariants Enforced

- Every ticket command validates that the ticket and all referenced entities belong to the active tenant (enforced by EF global query filters + `ApplicationDbContext.PrepareChanges`).
- Immutability: `TicketMessage` and `TicketEvent` records are append-only; no update or delete paths exist.
- Optimistic concurrency: `Ticket.Version` (`xmin`) ensures conflicting simultaneous writes return `DbUpdateConcurrencyException` (mapped to HTTP 409 by the global exception handler).
- Reopen window: `ReopenTicketCommand` rejects reopening after 48 hours from `ResolvedAt`.

## Verification

- `dotnet test backend\SignalDesk.Tests\SignalDesk.Tests.csproj -m:1` — passed (**44 tests**, up from 15).
- All five new ticket command tests cover: valid transitions, invalid-status guard (throws `ConflictException`), not-found guard (throws `NotFoundException`), event emission side effects.
- Full solution builds without warnings: `dotnet build backend\SignalDesk.slnx`.

## Known Scope Deferral to Phase 6+

- `TicketNumber` is generated as a global identity sequence; per-tenant sequential numbering would require one Postgres sequence per tenant. Deferred to a future migration when operational reporting requires it.
- `CloseTicket` / auto-close timer: the `Closed` status exists in the state machine and is guarded against writes, but the automated 48-hour close background job is deferred to the SLA worker phase (Phase 10).
- Outbox events: `OutboxMessage` table exists and is EF-configured. Actual outbox publisher worker is Phase 6.

**Result: Phase 5 exit criteria are met. The complete ticketing lifecycle, customer management, team management, and state machine tests are implemented.**
