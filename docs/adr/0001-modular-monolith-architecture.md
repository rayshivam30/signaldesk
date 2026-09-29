# ADR 0001: Modular Monolith with Asynchronous Background Workers

## Status
Accepted

## Context
SignalDesk requires high developer velocity, strict domain boundaries, and strong transactional integrity between related models (e.g. tickets, messages, events, and audit logs). Microservice architectures introduce distributed transaction overhead, network latency, and deployment complexity that are unnecessary and counterproductive at this stage.

## Decision
We adopt a **Modular Monolith** architecture inside an ASP.NET Core solution, structured into clean bounded contexts (`Identity`, `Organizations`, `Tickets`, `Knowledge`, `SLA`, `Notifications`, `Audit`). 
Asynchronous tasks (AI inference, SLA monitoring, and OpenSearch projections) run as decoupled background workers or `IHostedService` consumers sharing common domain/infrastructure contracts.

## Consequences
### Positive
* Single deployment unit for the API, zero network latency between internal module calls.
* Transactional atomicity: DB operations across aggregates within the same boundary can commit atomically.
* Straightforward local development and debugging.

### Negative / Trade-offs
* Requires strict code discipline to prevent accidental coupling across module boundaries (enforced by internal interfaces and folder encapsulation).
