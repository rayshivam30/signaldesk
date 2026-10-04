# Phase 10 — SLA & Notifications Exit Review

## Delivered

- Organization-specific policy overrides are stored in PostgreSQL by customer tier and ticket priority. Unset entries use the documented deployment defaults.
- Organization admins can edit response and resolution targets; managers can review them. Durations are validated on the server.
- Ticket creation calculates deadlines using server UTC time. Reopening recalculates the resolution deadline from the current policy.
- A customer-visible agent reply pauses the resolution clock while waiting for the customer. A customer reply extends the deadline by the exact paused duration and resumes the clock.
- The background monitor emits risk and breach events using server time. A unique database idempotency key prevents duplicate events across repeated polls and concurrent workers.
- SLA events, durable in-app notifications, and outbox requests are written together. Notification delivery is asynchronous and retried by the existing outbox relay; ticket commands do not call notification providers.
- Support users can view and mark notifications read. SLA changes are broadcast over SignalR to refresh open ticket and notification views.

## Exit criteria

- [x] SLA decisions use server time.
- [x] Breach and risk events are deduplicated by persistent keys and a unique constraint.
- [x] Notification work is isolated from ticket request processing and retried through the outbox.

## Verification and operational limits

- Release solution build: passed with zero warnings and errors.
- Backend suite: 76 tests passed, including policy overrides, deadline pause/resume, reopen recalculation, notification queuing, and event de-duplication.
- Frontend lint and production build: passed.
- EF Core reports no pending model changes after the generated migration.
- Docker Desktop was unavailable in this environment, so PostgreSQL/RabbitMQ runtime integration could not be exercised here.

**Result: Phase 10 exit criteria are met. Runtime integration remains an environment-level verification item.**
