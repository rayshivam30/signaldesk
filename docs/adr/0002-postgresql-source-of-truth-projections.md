# ADR 0002: PostgreSQL as Transactional Source of Truth and Search Projections

## Status
Accepted

## Context
SignalDesk requires search across millions of ticket messages and semantic vector retrieval over knowledge articles, while maintaining absolute data integrity for tickets, audit logs, and user permissions.

## Decision
* **PostgreSQL** is the sole authoritative transactional source of truth for all business entities.
* **OpenSearch** and **Redis** are strictly treated as rebuildable, read-optimized search indices and caches.
* An outage or data loss in OpenSearch or Redis will never compromise transactional correctness; search projections can be completely rebuilt from PostgreSQL at any time.

## Consequences
### Positive
* Zero risk of data corruption or divergence between disparate primary stores.
* Simpler backup, restore, and point-in-time recovery strategies.
* Read/write split allows search load to scale independently from OLTP transactions.

### Negative / Trade-offs
* Eventual consistency between PostgreSQL commits and OpenSearch index availability (typically sub-second).
