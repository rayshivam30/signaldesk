# ADR 0003: Multi-Tenancy Isolation Strategy

## Status
Accepted

## Context
SignalDesk serves multiple business organizations. Security and privacy require strict tenant data isolation, preventing any user from accessing another organization's records.

## Decision
We adopt a **Shared Database, Discriminator Column (`organization_id`) with Global Query Filters** strategy:
1. Every tenant-scoped table includes an `organization_id` foreign key referencing `organizations(id)` with a NOT NULL constraint and B-tree index.
2. The authenticated user's verified `tenant_id` claim is extracted after authentication and registered as a scoped `ITenantContext`.
3. Entity Framework Core automatically applies global query filters on all tenant entities. A missing tenant context filters out every tenant row; it never disables the filter.
4. Tenant IDs are never accepted from client-supplied headers, HTTP request bodies, route params, or query strings as authorization context. `X-Tenant-Id` is ignored.
5. Writes to tenant-scoped entities require a tenant context and reject entities whose `OrganizationId` does not match it.

## Consequences
### Positive
* High resource efficiency and minimal database connection overhead.
* Straightforward schema migrations across all tenants simultaneously.
* Automatic ORM-level enforcement prevents unscoped reads and cross-tenant writes by default.

### Negative / Trade-offs
* Care must be taken when executing raw SQL queries or background workers. They must explicitly provide tenant scope or deliberately opt into a reviewed cross-tenant operation.
