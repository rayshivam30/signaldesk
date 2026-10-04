# Event contracts and asynchronous messaging

This directory documents RabbitMQ event envelopes, routing keys, payloads, and
consumer expectations.

- [Domain and integration event contracts](contracts.md) — the event envelope
  and ticket, knowledge, SLA, AI, and notification event payloads.

Consumers must tolerate at-least-once delivery. The transactional outbox retry
and replay procedures are documented in the [deployment and recovery guide](../deployment.md).
