# Phase 6 — Transactional Outbox & RabbitMQ Event Streaming Exit Review

Reviewed against `SignalDesk_Production_Roadmap.pdf` on 2026-10-04.

## Exit Criteria

- [x] The Transactional Outbox pattern is implemented. Domain events are written to the `outbox_messages` table atomically within the same database transaction as the business change. The outbox publisher delivers them to RabbitMQ asynchronously.
- [x] RabbitMQ integration is complete. A durable topic exchange (`signaldesk.events`) is declared on every publish. Routing keys follow the pattern `{AggregateType}.{EventType}` (e.g. `Ticket.TicketCreated`).
- [x] At-least-once delivery is enforced. Failed messages are retried up to three times; after three failures the message moves to `"Failed"` status (dead-letter equivalent).
- [x] The broker abstraction is testable. `IMessageBroker` decouples command handlers from RabbitMQ; tests use `RecordingBroker` and `FailingBroker` fakes.
- [x] Outbox publisher tests validate: successful publish and mark-processed, retry-count increment on failure, dead-letter promotion after max retries, empty-batch no-op, already-processed skip. All 49 tests pass.

## Implemented

### Domain Events Enqueued

| Command | Outbox Event | Routing Key |
| :--- | :--- | :--- |
| `CreateTicketCommand` | `TicketCreated` | `Ticket.TicketCreated` |

Additional commands (AssignTicket, ResolveTicket, EscalateTicket, etc.) will enqueue their events in subsequent phases when downstream consumers are introduced.

### New Components

| Component | Location | Purpose |
| :--- | :--- | :--- |
| `IMessageBroker` | `Application/Common/Interfaces` | Abstraction for publishing domain events |
| `IOutboxService` | `Application/Common/Interfaces` | Abstraction for enqueueing events within a transaction |
| `OutboxService` | `Infrastructure/Messaging` | EF-backed implementation; participates in the current `DbContext` unit of work |
| `RabbitMqMessageBroker` | `Infrastructure/Messaging` | RabbitMQ implementation; persistent connection with auto-recovery |
| `RabbitMqOptions` | `Infrastructure/Messaging` | Configuration: host, port, credentials, exchange name |
| `OutboxPublisherService` | `Infrastructure/Messaging` | `BackgroundService`; polls pending rows, publishes, updates status |
| `OutboxPublisherOptions` | `Infrastructure/Messaging` | Configuration: polling interval (default 5s), batch size (default 50) |

### Architecture Decisions

- **Topic exchange** (`signaldesk.events`): all events flow through one exchange; consumers subscribe with routing key patterns (e.g. `Ticket.*`, `#`). No per-event-type queue coupling at publish time.
- **Tracked entity mutation + `SaveOutboxChangesAsync`**: the background publisher mutates loaded entities and calls a dedicated save method that bypasses the per-request tenant write guard (the worker has no user session).
- **`InternalsVisibleTo`**: `ProcessBatchAsync` is `internal` to prevent accidental direct calls; the test project accesses it via `InternalsVisibleTo` on the Infrastructure assembly.

## Verification

- `dotnet test backend\SignalDesk.Tests\SignalDesk.Tests.csproj -m:1` — passed (**49 tests**, up from 44).
- Full solution build: `dotnet build backend\SignalDesk.slnx` — succeeded, zero warnings.
- No migration needed: `outbox_messages` table was created in Phase 3's `InitialCreate` migration.

## Configuration

Add to environment-specific configuration (or `appsettings.json` for local development):

```json
{
  "RabbitMQ": {
    "Host": "localhost",
    "Port": 5672,
    "Username": "signaldesk",
    "Password": "<locally-configured RabbitMQ password>",
    "ExchangeName": "signaldesk.events"
  },
  "OutboxPublisher": {
    "PollingIntervalSeconds": 5,
    "BatchSize": 50
  }
}
```

`ExchangeName` and `OutboxPublisher` are optional — defaults are applied if omitted.

**Result: Phase 6 exit criteria are met. The transactional outbox and RabbitMQ event streaming infrastructure is operational.**
