# Architecture decision records

This directory keeps the accepted architectural decisions that guide
SignalDesk's implementation.

| ADR | Decision | Status |
| --- | --- | --- |
| [0001](0001-modular-monolith-architecture.md) | Modular monolith with asynchronous background workers | Accepted |
| [0002](0002-postgresql-source-of-truth-projections.md) | PostgreSQL as source of truth with derived search projections | Accepted |
| [0003](0003-multi-tenancy-isolation-strategy.md) | Shared-database multi-tenancy with query filters | Accepted |
| [0004](0004-transactional-outbox-with-rabbitmq.md) | Transactional outbox for reliable event publishing | Accepted |
| [0005](0005-optimistic-concurrency-control.md) | Optimistic concurrency for ticket operations | Accepted |
| [0006](0006-jwt-authentication-and-role-claims.md) | JWT authentication and role claims | Accepted |

See the [system architecture](../architecture/system-architecture.md) for how
these decisions fit together.
