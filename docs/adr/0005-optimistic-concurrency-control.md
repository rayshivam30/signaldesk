# ADR 0005: Optimistic Concurrency Control for Ticket Operations

## Status
Accepted

## Context
Multiple support agents or automated background processes may attempt to view, claim, or update a ticket simultaneously. Pessimistic database locking causes contention, locks rows during user think-time, and risks abandoned locks on browser disconnects.

## Decision
We enforce **Optimistic Concurrency Control (OCC)** using a concurrency token:
1. The `tickets` aggregate contains a `row_version` token (PostgreSQL `xmin` / `bytea` version timestamp).
2. Read operations return the version token in the resource envelope or `ETag` HTTP response header.
3. Update endpoints require the client to supply the token (`If-Match` header or version field in request).
4. If a conflict occurs, Entity Framework Core throws `DbUpdateConcurrencyException`, and the API responds with `409 Conflict` (RFC 7807) prompting the client to reload current state.

## Consequences
### Positive
* High read throughput without row locking.
* Prevents silent data overwrites (lost update anomaly).
* Robust behavior across distributed, stateless web clients.

### Negative / Trade-offs
* Clients must handle `409 Conflict` gracefully and refresh their UI.
