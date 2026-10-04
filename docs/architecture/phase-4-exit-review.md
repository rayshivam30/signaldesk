# Phase 4 — Identity & Tenancy Exit Review

Reviewed against `SignalDesk_Production_Roadmap.pdf` on 2026-09-29.

## Exit criteria

- [x] Cross-tenant access is blocked. Tenant context comes from a validated JWT claim; client tenant headers are ignored. EF query filters return `WHERE FALSE` without a tenant and select only the active tenant when present. Tenant-scoped writes reject missing or mismatched tenant IDs.
- [x] Permissions are tested. Support roles are required for ticket routes, assignment is limited to admins/managers, and organization user creation is admin-only. Automated tests validate signed role claims; live API smoke checks confirmed an agent receives 403 on user creation and anonymous ticket requests receive 401.
- [x] Security-sensitive actions are auditable. Organization registration, successful login, failed login attempts for a known organization, and user creation append tenant-scoped audit events; application code rejects audit update/delete operations.

## Implemented

- JWT bearer authentication validates HS256 signatures, issuer, audience, and expiration. Access tokens expire after 30 minutes by default.
- Passwords use ASP.NET Core's `PasswordHasher<User>`; account passwords are never returned or logged.
- `POST /api/v1/auth/register-organization` creates an organization and its first admin; `POST /api/v1/auth/login` issues tokens; `GET /api/v1/auth/me` reads the signed identity.
- `POST /api/v1/organization/users` allows an organization admin to create tenant users with one of the three supported roles.
- Authorization is required by default for API routes unless a route is explicitly marked anonymous.
- `X-Tenant-Id` is no longer accepted as tenant context. Tenant-scoped writes and audit logs are guarded in `ApplicationDbContext`.

## Verification

- `dotnet test backend/SignalDesk.Tests/SignalDesk.Tests.csproj --no-restore -m:1` — passed (15 tests).
- Live API smoke check against local PostgreSQL/Redis/RabbitMQ/OpenSearch: organization registration returned 201; admin user creation returned 201; agent login succeeded; agent user creation returned 403; anonymous ticket access returned 401; a spoofed `X-Tenant-Id` did not change the token's organization.
- Verified `OrganizationRegistered`, `LoginSucceeded`, and `UserCreated` audit rows in PostgreSQL. Removed the temporary verification organization and its audit rows afterward.

The signing key is supplied through local .NET user secrets or protected environment configuration. Non-development deployments must supply `Authentication__Jwt__SigningKey` (at least 32 bytes), issuer, and audience through deployment configuration.

**Result: Phase 4 exit criteria are met for the implemented identity and tenancy slice.**
