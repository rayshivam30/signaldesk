# ADR 0004: Transactional Outbox Pattern for Reliable Event Publishing

## Status
Accepted

## Context
When business actions happen (e.g. ticket created, agent assigned, ticket resolved), integration events must be published to RabbitMQ. If the database transaction commits but the network call to RabbitMQ fails (or vice versa), the system enters an inconsistent state (dual-write problem).

## Decision
We implement the **Transactional Outbox Pattern**:
1. During any entity modification, integration events are serialized and inserted into an `outbox_messages` table within the same database transaction.
2. A lightweight background worker (`OutboxProcessor`) periodically polls or listens for new records, publishes them to RabbitMQ, and marks them as `Processed`.
3. Consumers on RabbitMQ must be idempotent, expecting at-least-once message delivery.

## Consequences
### Positive
* Guarantees zero lost events even if RabbitMQ crashes or network fails.
* Decouples HTTP request latency from message broker round-trips.
* Eliminates two-phase commit (2PC) complexity.

### Negative / Trade-offs
* Introduces a small polling interval (e.g., 200–500ms) or CDC requirement, and requires message deduplication logic in consumers.
