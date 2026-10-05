# Architecture and system design

Use these documents to understand SignalDesk's system topology, data model, and
implementation phase reviews.

## Design references

- [System architecture](system-architecture.md) — topology, module boundaries,
  and failure handling.
- [Entity relationship diagram](erd.md) — PostgreSQL entities, relationships,
  indexes, and concurrency tokens.

## Phase reviews

| Phase | Focus | Review |
| --- | --- | --- |
| 2 | Domain and system design | [Exit review](phase-2-exit-review.md) |
| 3 | Backend foundation | [Exit review](phase-3-exit-review.md) |
| 4 | Identity and tenancy | [Exit review](phase-4-exit-review.md) |
| 5 | Ticketing vertical slice | [Exit review](phase-5-exit-review.md) |
| 6 | Event-driven processing | [Exit review](phase-6-exit-review.md) |
| 7 | AI pipeline | [Exit review](phase-7-exit-review.md) |
| 8 | Knowledge and retrieval-augmented generation | [Exit review](phase-8-exit-review.md) |
| 9 | Search and realtime | [Exit review](phase-9-exit-review.md) |
| 10 | SLA and notifications | [Exit review](phase-10-exit-review.md) |
| 11 | Observability and reliability | [Exit review](phase-11-exit-review.md) |
| 15 | Production simulation and resilience | [Exit review](phase-15-exit-review.md) |

Phase 14 deployment, CI/CD, migration, and rollback material is in the
[deployment guide](../deployment.md). The project roadmap covers phases 0–15;
standalone exit-review documents are available for the phases listed above.
For the complete documentation index, return to the [repository README](../../README.md#documentation).
