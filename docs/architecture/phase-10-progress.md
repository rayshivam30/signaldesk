# Phase 10 — SLA & Notifications Progress

## Implemented in the current slice

- Ticket creation computes first-response and resolution deadlines from server UTC time using configurable customer-tier and priority targets.
- The SLA monitor periodically evaluates active tickets and appends `SLARiskDetected` / `SLABreached` timeline events.
- SLA event keys are unique per organization, ticket, event kind, metric, and deadline. Concurrent workers cannot commit duplicate events.
- The same transaction writes SLA events and outbox messages. The outbox relay supplies bounded retry behavior; notification requests are represented by `NotificationRequested` messages.
- Successful SLA evaluations publish ticket refresh events over the existing SignalR publisher. Broadcast failure remains non-blocking.
- The ticket UI's priority values now match the API enum (`Urgent` rather than the unsupported `Critical`).

## Remaining before Phase 10 exit

- Policies are currently deployment configuration shared by all organizations. Tenant-managed policy persistence and administration are still needed for per-organization overrides.
- `NotificationRequested` is queued and retried, but there is not yet a channel consumer for email or a durable in-app notification inbox.
- SLA pausing/resuming behavior when waiting for a customer and SLA recalculation on reopen need to be connected to policy semantics.
- Runtime integration against PostgreSQL and RabbitMQ is still needed to validate concurrent worker behavior and outbox delivery.

## Verification so far

- Release solution build: passed with zero warnings and errors.
- Backend tests: 74 passed.
- Frontend lint: passed.
- Frontend production build: passed. Vite reports existing config-loader and ineffective dynamic-import warnings.

**Phase 10 remains in progress; exit criteria are not yet claimed.**
