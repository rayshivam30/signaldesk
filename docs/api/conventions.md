# API Conventions & Guidelines

This document specifies the global conventions for all REST APIs in **SignalDesk**.

---

## 1. URL Structure & Versioning

All API routes follow URL-based versioning and pluralized resource naming:
```
https://api.signaldesk.internal/api/v1/{resource}
```
* **Authentication**: Authorization header with Bearer JWT: `Authorization: Bearer <token>`
* **Tenant Identification**: The tenant/organization is derived strictly from the verified JWT claims (`tenant_id`), **never** from client-supplied URL path or query params.

### Authentication and tenant identity

- `POST /api/v1/auth/register-organization` creates an organization and its first `OrganizationAdmin` account. The initial password must be 12–128 characters.
- `POST /api/v1/auth/login` accepts `organizationSlug`, `email`, and `password`. Invalid organization, user, password, or inactive account all return the same `401 Unauthorized` response.
- Successful authentication returns a short-lived signed JWT. Send it as `Authorization: Bearer <token>`.
- The API validates the signature (HS256), issuer, audience, and expiry. The organization context comes only from the signed `tenant_id` claim. `X-Tenant-Id` is ignored.
- Tenant-scoped reads with no authenticated tenant return no rows; writes without a tenant or with a mismatched tenant are rejected.
- `POST /api/v1/organization/users` creates a user inside the caller's tenant and requires the `OrganizationAdmin` role. Ticket endpoints require an authenticated support role; ticket assignment requires `OrganizationAdmin` or `SupportManager`.
- Local signing keys belong in .NET user secrets or environment variables. Non-development deployments must supply `Authentication__Jwt__SigningKey` (at least 32 bytes), `Authentication__Jwt__Issuer`, and `Authentication__Jwt__Audience` through a secret manager or protected environment configuration.

---

## 2. Standard Response Envelopes

### Single Resource Response (`200 OK`, `201 Created`)
```json
{
  "data": {
    "id": "7b049688-dc7d-41ae-9a64-773df0fb8aa6",
    "ticketNumber": 1042,
    "subject": "Cannot access billing portal",
    "status": "Open",
    "priority": "High",
    "createdAt": "2026-09-29T10:30:00Z",
    "version": "AAAAAAAAB9Q="
  }
}
```

### Paginated Collection Response (`200 OK`)
All collection endpoints return pagination metadata:
```json
{
  "data": [
    {
      "id": "7b049688-dc7d-41ae-9a64-773df0fb8aa6",
      "ticketNumber": 1042,
      "subject": "Cannot access billing portal",
      "status": "Open",
      "priority": "High"
    }
  ],
  "pagination": {
    "page": 1,
    "pageSize": 20,
    "totalCount": 142,
    "totalPages": 8,
    "hasNextPage": true,
    "hasPreviousPage": false
  }
}
```

---

## 3. Standardized Error Format (RFC 7807 Problem Details)

All `4xx` and `5xx` error responses adhere strictly to the RFC 7807 standard:

### Validation Error (`400 Bad Request`)
```json
{
  "type": "https://signaldesk.io/errors/validation-error",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "detail": "The request payload failed schema validation.",
  "instance": "/api/v1/tickets",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "errors": {
    "Subject": ["'Subject' must not be empty.", "'Subject' must be under 200 characters."],
    "Priority": ["Invalid priority value. Allowed: Low, Medium, High, Urgent."]
  }
}
```

### Optimistic Concurrency Conflict (`409 Conflict`)
```json
{
  "type": "https://signaldesk.io/errors/concurrency-conflict",
  "title": "Resource Conflict",
  "status": 409,
  "detail": "The ticket has been modified by another user since you loaded it. Please reload the latest ticket state before retrying.",
  "instance": "/api/v1/tickets/7b049688-dc7d-41ae-9a64-773df0fb8aa6/status",
  "traceId": "00-8a3c010d8a562d1b-01"
}
```

---

## 4. Query Parameters: Filtering, Sorting, and Pagination

| Parameter | Type | Example | Description |
| :--- | :--- | :--- | :--- |
| `page` | Integer | `?page=2` | 1-based page index (default: 1). |
| `pageSize` | Integer | `?pageSize=25` | Number of items per page (default: 20, max: 100). |
| `status` | String / Array | `?status=Open,Assigned` | Comma-separated status filters. |
| `priority` | String | `?priority=High` | Priority filter. |
| `assignedAgentId`| UUID | `?assignedAgentId=me` or UUID | Filter by assigned agent or current user. |
| `sort` | String | `?sort=-createdAt` | Field sorting. Prefix `-` denotes descending order. |

---

## 5. Idempotent Retries (`Idempotency-Key`)

For state-mutating operations that clients may retry on network disconnects (e.g. `POST /api/v1/tickets`, `POST /api/v1/tickets/{id}/messages`, customer-portal writes, and signed inbound email), clients may supply an `Idempotency-Key` HTTP header. The inbound email webhook requires it:

```http
POST /api/v1/tickets HTTP/1.1
Host: api.signaldesk.internal
Authorization: Bearer <token>
Idempotency-Key: e116a4e3-30c1-4bcf-a548-d3db6ff91873
Content-Type: application/json
```

* **Behavior**:
  1. Scope the key by verified tenant and operation: `idempotency:{tenant_id}:{operation}:{key}`. Store a hash of the normalized request with it.
  2. Atomically reserve a new key (Redis `SET NX` with a 60-second lease). The same key with a different request hash returns `409 Conflict`.
  3. A completed key returns the saved HTTP status and response body without re-executing the operation. Keep completed responses for 24 hours.
  4. A concurrent request while the reservation is in progress receives `409 Conflict` with a retry-after hint. Expired reservations may be retried; operations must still use database constraints and transactional outbox protection for durable correctness.

Redis is an optimization for replay detection, not the source of truth. If Redis is unavailable, requests that supply an idempotency key fail with `503 Service Unavailable` and a retry hint; requests without a key follow the ordinary endpoint behavior. The API must not claim durable exactly-once execution: clients can retry after the 24-hour retention window, so business-level uniqueness constraints remain necessary where duplicate creation would be harmful.
