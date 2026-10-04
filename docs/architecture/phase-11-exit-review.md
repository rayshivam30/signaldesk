# Phase 11 — Observability & Reliability Exit Review

## Delivered

- ASP.NET Core requests, outbound HTTP calls, runtime metrics, and SignalDesk worker spans are instrumented with OpenTelemetry.
- Traces and metrics export over OTLP when `OTEL_EXPORTER_OTLP_ENDPOINT` is configured. The Compose observability profile supplies an OpenTelemetry Collector, Jaeger, Prometheus, and Grafana.
- Structured JSON logs include service name, trace ID, span ID, and correlation ID. The API accepts a bounded `X-Correlation-ID` value or generates one and returns it in the response header.
- Trace context is persisted with transactional outbox rows, injected into RabbitMQ message headers, and continued by the AI triage consumer.
- Worker metrics cover item outcomes, errors, durations, AI run outcomes and latency, outbox delivery outcomes and backlog, and dependency health and check duration.
- The provisioned Grafana dashboard covers HTTP latency and status rates, RabbitMQ ready messages, worker outcomes/durations/errors, AI outcomes/latency, outbox backlog/delivery, and dependency health.
- `/health` continues to return per-dependency status and duration. A background collector refreshes dependency metrics every 30 seconds and logs degraded/unhealthy checks.
- Added an EF migration to store trace context on outbox messages.

## Local observability

Start the optional monitoring stack:

```powershell
docker compose --profile observability up -d
```

Configure the API process to export telemetry to the local collector, then start the API:

```powershell
$env:OTEL_SERVICE_NAME = 'signaldesk-api'
$env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://localhost:4317'
dotnet run --project backend/SignalDesk.Api
```

For an existing database, apply the new migration first:

```powershell
dotnet ef database update --project backend/SignalDesk.Infrastructure --startup-project backend/SignalDesk.Api
```

Open Grafana at `http://localhost:3001` (local admin credentials are in `docker-compose.yml`), Jaeger at `http://localhost:16686`, Prometheus at `http://localhost:9090`, and dependency health at `/health`.

## Exit criteria

- [x] A workflow carries trace context from the originating request through the outbox and RabbitMQ to the worker.
- [x] Dependency failures are reported through `/health`, structured warning logs, and dashboard metrics.
- [x] Dashboards expose latency, errors, queue/backlog state, workers, and AI activity for identifying what happened, where, and when.

## Verification and operational limits

- Release solution build: passed with zero warnings and errors.
- Backend suite: 76 tests passed.
- `docker compose --profile observability config --quiet`: passed.
- Docker Compose runtime verification: PostgreSQL, Redis, RabbitMQ, OpenSearch, the OpenTelemetry Collector, Jaeger, Prometheus, and Grafana all started. API `/health` reported PostgreSQL, Redis, RabbitMQ, and OpenSearch healthy.
- Prometheus reported both configured scrape targets up and returned API HTTP metrics, RabbitMQ queue metrics, four healthy dependency gauges, and outbox metrics.
- Grafana's provisioned `SignalDesk Operations` dashboard API returned successfully.
- A synthetic outbox event referencing a nonexistent ticket produced one Jaeger trace with connected `GET /` → `rabbitmq publish` → `ai triage consume` spans. The test outbox row was removed after verification; no ticket or AI provider data was changed.
- The collector exporter is configured as `otlp_grpc` to avoid the deprecated `otlp` alias.

**Result: Phase 11 implementation and exit criteria are met, including live local runtime verification.**
