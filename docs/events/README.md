# Event contracts and asynchronous messaging

These documents describe the events exchanged by SignalDesk's background
workflows.

## Contract reference

- [Domain and integration event contracts](contracts.md) — event envelopes,
  routing keys, payloads, and consumer expectations for ticket, knowledge, SLA,
  AI, and notification events.

Consumers must tolerate at-least-once delivery. Outbox retry and replay
procedures are covered in the [deployment and recovery guide](../deployment.md).
See the [system architecture](../architecture/system-architecture.md) for the
broader service and worker design.
