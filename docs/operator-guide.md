# SignalDesk operator guide

## Start and upgrade

1. Copy `.env.example` to `.env`, set unique database, RabbitMQ, Grafana, and JWT secrets, and keep the file out of source control.
2. Run `pwsh scripts/setup-local.ps1` for a first install. Existing named volumes keep their original database and RabbitMQ credentials; either restore those values or deliberately recreate the volumes after backing up data.
3. Apply schema updates with `dotnet ef database update --project backend/SignalDesk.Infrastructure --startup-project backend/SignalDesk.Api`.
4. Run the API and frontend separately, or use `docker compose --profile application up -d --build` after migration.

The browser session uses HttpOnly cookies. Set `Cors:AllowedOrigins` to the exact frontend origin when the SPA and API are on different origins, and serve production traffic over HTTPS so cookies are Secure.

For customer access, create a user invitation from **Organization Users** and link it to a customer with the same email address. The invite and password-reset links are single use; SMTP must be configured under `Email:Smtp`. TOTP MFA can be enrolled from **Account security**. Keep the Data Protection key ring persistent (`DataProtection:Path`) so enrolled MFA secrets remain decryptable after restarts.

Inbound email providers should POST the raw JSON body to `/api/v1/inbound/email` and send `X-SignalDesk-Signature` as the lowercase hex HMAC-SHA256 of those exact body bytes, using `Email:Inbound:SharedSecret`. The payload is `{ "organizationSlug", "from", "subject", "body" }`. Ticket replies use `#<ticket number>` or `SD-<ticket number>` in the subject; other messages create a new ticket for a pre-existing customer email. Outbound customer reply notifications use the configured SMTP relay.

## Health and dependencies

`GET /health` reports PostgreSQL, Redis, RabbitMQ, and OpenSearch checks. A degraded or unhealthy dependency returns HTTP 503. Check `docker compose ps` and `docker compose logs <service>` before restarting. The API uses PostgreSQL as its source of truth; OpenSearch outages should degrade search to PostgreSQL.

## Backups and recovery

Back up PostgreSQL and the `attachments_data` volume before migrations and before destructive Compose volume changes. Preserve `.env` and provider credentials in a secrets manager, not in incident notes. RabbitMQ messages are published from the transactional outbox; inspect failed rows by organization and correlation ID before replay. Do not replay the same business event with a new correlation ID unless duplicate handling has been reviewed.

Attachments are stored on the API host in tenant/ticket-specific directories. Uploads are limited to 10 MiB and PDF, PNG, JPEG, or UTF-8 text signatures. Malware scanning and object-store replication are not included; keep this local storage behind the same backup and access controls as PostgreSQL.

## Auto-close

Resolved tickets are closed after 48 hours by default. Configure `AutoClose:IdleHours` and `AutoClose:PollIntervalMinutes`. The worker appends a `TicketAutoClosed` timeline event. Closed tickets cannot receive replies.

## Performance probes

Use `scripts/phase15-load-test.mjs` only against an isolated environment. The probe reports percentile latency and rejects non-success responses. Run the authenticated workflow harness with dedicated credentials and seeded records before making an SLA claim; production traffic is not test data.

## Staging

The manual `Deploy SignalDesk staging` workflow builds/pushes the images, applies EF migrations, deploys the API, worker, and frontend Container Apps, and sets the frontend origin. Configure the protected `staging` GitHub environment with `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `STAGING_GHCR_READ_TOKEN`, `STAGING_POSTGRES_MIGRATION_CONNECTION`, `STAGING_POSTGRES_RUNTIME_CONNECTION`, `STAGING_REDIS_CONNECTION`, `STAGING_RABBITMQ_HOST`, `STAGING_RABBITMQ_PORT`, `STAGING_RABBITMQ_USERNAME`, `STAGING_RABBITMQ_PASSWORD`, `STAGING_OPENSEARCH_URL`, `STAGING_JWT_SIGNING_KEY`, `STAGING_SMTP_HOST`, `STAGING_SMTP_PORT`, `STAGING_SMTP_USERNAME`, `STAGING_SMTP_PASSWORD`, `STAGING_SMTP_FROM_ADDRESS`, and `STAGING_INBOUND_EMAIL_SHARED_SECRET` (at least 32 bytes). Set the optional Actions variable `STAGING_OTEL_EXPORTER_OTLP_ENDPOINT` to a reachable collector endpoint to enable telemetry export. The workload identity needs resource-group deployment permissions and a package reader token for GHCR.

Use a schema owner/migration database account only in the migration step. The runtime connection must use a separate role limited to application data access; do not grant it schema ownership or DDL privileges. The migration account needs DDL access for EF migrations.

Production uses the corresponding `PROD_POSTGRES_MIGRATION_CONNECTION`, `PROD_POSTGRES_RUNTIME_CONNECTION`, and optional `PROD_OTEL_EXPORTER_OTLP_ENDPOINT` settings in the protected `production` environment.

The Bicep provisions API/worker/frontend Container Apps, Log Analytics, and persistent Azure Files shares for attachments and Data Protection keys. PostgreSQL, Redis, RabbitMQ, OpenSearch, SMTP, and the inbound-email provider are supplied through protected environment secrets. The API and worker have liveness/readiness probes; worker replicas remain pinned to one while scheduled jobs without distributed leases run. Configure Azure Monitor alert rules and an OTLP collector/action destination for paging; a green probe alone does not alert an operator. The default Container Apps URL is HTTPS; custom domains still need DNS ownership and certificate binding. Review service networking, backups, and costs before the first deployment.
