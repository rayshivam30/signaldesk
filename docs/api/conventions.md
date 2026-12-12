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
    "version": 2041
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

The agent app sends the numeric ticket version read when opening an action as
a quoted HTTP header, for example `If-Match: "2041"`. Use it on assignment,
start, escalation, resolution and reopening. A stale value returns 409, and
a malformed value returns 400. Reload before retrying. Clients that omit the
header retain the existing EF concurrency check for overlapping saves only.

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

The database stores the request hash alongside each ticket or message.
The ticket key is scoped to the organization and the message key to the
ticket. On a sequential retry with the same content, the handler returns the
existing entity. Reusing a key with different content returns 409. Reuse the
same key for retries of a pending submission. Generate a new one when editing
the submission. The outbox still delivers at least once.
