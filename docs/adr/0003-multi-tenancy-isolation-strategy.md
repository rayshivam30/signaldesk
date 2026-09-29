# ADR 0003: Multi-Tenancy Isolation Strategy

## Status
Accepted

## Context
SignalDesk serves multiple business organizations. Security and privacy require strict tenant data isolation, preventing any user from accessing another organization's records.

## Decision
We adopt a **Shared Database, Discriminator Column (`organization_id`) with Global Query Filters** strategy:
1. Every tenant-scoped table includes an `organization_id` foreign key referencing `organizations(id)` with a NOT NULL constraint and B-tree index.
2. The authenticated user's `tenant_id` claim is extracted in middleware and registered as a scoped `ITenantContext`.
3. Entity Framework Core automatically applies global query filters on all tenant entities: `builder.Entity<Ticket>().HasQueryFilter(t => t.OrganizationId == _tenantContext.OrganizationId)`.
4. Tenant IDs are never accepted from client-supplied HTTP request bodies, route params, or query strings to prevent IDOR attacks.

## Consequences
### Positive
* High resource efficiency and minimal database connection overhead.
* Straightforward schema migrations across all tenants simultaneously.
* Automatic compile-time and ORM-level enforcement eliminates accidental query leakage.

### Negative / Trade-offs
* Care must be taken when executing raw SQL queries or background workers running without an ambient HTTP request context (must explicitly provide tenant scope).
