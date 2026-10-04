# Phase 15 — Production Simulation & Resilience Exit Review

## Delivered

- Outbox shutdown cancellation no longer increments a retry or marks a message
  failed. The pending row remains available to the next process.
- A successfully completed triage run makes redelivery of its
  `TicketCreated` event a no-op, preventing another AI request and duplicate
  `AIAnalysisCompleted` outbox event.
- Tests cover broker failures through the retry/dead-letter limit, cancellation
  during publish, duplicate ticket-created delivery, a transient AI timeout
  followed by recovery, exhausted AI provider failures, and PostgreSQL, Redis,
  and OpenSearch dependency failures.
- Added a bounded Node.js GET load probe with concurrency and duration limits,
  p50/p95/max latency, status counts, and a loopback-only default. Remote load
  requires an explicit `--allow-remote` flag.
- Deployment documentation now describes dependency recovery, outbox replay,
  AI provider timeout behavior, the load probe, and the recovery checklist.

## Verification

- Release backend suite: 96 passed; 2 skipped. The skipped tests are the
  credential-gated PostgreSQL migration/outbox and RabbitMQ event-contract
  integrations.
- Local API root load probe, 10 seconds at concurrency 8: 7,655 responses,
  0 errors, all HTTP 200, 765.36 requests/second, p50 8.99 ms, p95 18.23 ms,
  max 203.92 ms. The first warm-up run at that concurrency had eight request
  errors; the repeated run after warm-up was clean. This is a local
  root-endpoint responsiveness baseline, not a production capacity claim or a
  write-path benchmark.
- Docker Desktop dependencies PostgreSQL, Redis, and OpenSearch report healthy.
  The RabbitMQ container reports healthy, but the running API's `/health`
  returns 503 because its RabbitMQ health check cannot authenticate. The API's
  PostgreSQL, Redis, and OpenSearch checks report healthy. The persistent local
  stack was left running and was not recreated or reconfigured.
- Phase 14's container image built and started successfully before the Phase
  15 source changes. A rebuild after those changes stalled during container
  NuGet restore; the Phase 15 source itself compiled and passed the backend
  suite on the host.

## Operational limits

- Live PostgreSQL and RabbitMQ integration tests were skipped because
  `SIGNALDESK_TEST_POSTGRES` and `SIGNALDESK_TEST_RABBITMQ_HOST` are not
  configured. The local RabbitMQ authentication mismatch should be corrected
  through the local secret configuration before claiming a fully green
  end-to-end stack.
- The load probe measured only `GET /` against the locally running API. Run
  authenticated workflow and write-path load tests with isolated staging data
  before setting production capacity limits.
- A completed AI triage is idempotent for sequential duplicate deliveries. If
  multiple worker replicas process the same redelivery concurrently, database
  uniqueness is not enforced for `AiRun`; review this before scaling competing
  AI consumers beyond the current single-process deployment model.
- Existing local containers still publish ports on all interfaces. The
  committed Compose source binds ports to loopback for future local stack
  creation; recreate services only after validating local credentials and
  preserving their persistent volumes.

## Exit criteria

- [x] Dependency and AI outages produce bounded retries or explicit unhealthy
  checks, with failure behavior covered by automated tests.
- [x] Duplicate successful ticket events do not repeat triage or publish a
  second completion event.
- [x] A local concurrent HTTP baseline was captured and a reusable bounded
  probe is checked in.
- [x] Recovery steps and operational limits are documented against current
  behavior.

**Result: Phase 15 implementation and documented simulation criteria are met.
Live broker/database integrations and staging business-flow capacity testing
remain deployment-environment verifications.**
