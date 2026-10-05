# Free-first local staging and CI/CD

## Personal-project path with no hosted infrastructure

Use the machine you already own as the first staging environment. Docker
Compose runs PostgreSQL, Redis, RabbitMQ, OpenSearch, the API, frontend, and
Mailpit locally. No Azure account, public DNS, paid SMTP account, or hosted
database is needed for this loop. Keep `.env` local and use synthetic data.

```powershell
pwsh scripts/setup-local.ps1
```

Open the frontend at `http://localhost:5173`, the API health endpoint at
`http://localhost:5141/health`, and Mailpit at `http://localhost:8025`. Mailpit
captures outbound email in a local inbox; it does not deliver mail to real
addresses. The Compose SMTP defaults point at Mailpit. Later, test real delivery
by configuring an SMTP-compatible provider with a free testing allowance; do
not put provider credentials in source control.

The local observability stack is optional and also runs on the same machine.
Set `OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4317` in `.env`, then
start both profiles so the API can reach the collector:

```powershell
docker compose --profile application --profile observability up -d --build
```

It provides an OpenTelemetry Collector, Jaeger, Prometheus, and Grafana. These
ports are bound to loopback. Stop the local stack when finished with
`docker compose --profile application --profile observability down`; this keeps
named database and broker volumes. Do not add `-v` unless you intend to erase
that local state.

### Free local load check

The k6 container is opt-in and bounded to at most 10 virtual users and five
minutes. Use a dedicated demo or test agent account and never point it at
production. Set credentials in the current PowerShell session, then run:

```powershell
$env:K6_ORGANIZATION_SLUG = 'acme-support'
$env:K6_EMAIL = 'sam@acme-support.demo'
$env:K6_PASSWORD = 'your-test-password'
$env:K6_VUS = '2'
$env:K6_DURATION = '30s'
docker compose --profile application --profile load-test run --rm k6
Remove-Item Env:K6_PASSWORD, Env:K6_EMAIL, Env:K6_ORGANIZATION_SLUG
```

This checks login and ticket-list reads; it creates no tickets. It is a local
baseline, not a production capacity claim. The existing authenticated workflow
harness is available as `npm run load:authenticated` when you specifically
need to exercise write paths against isolated test data.

### Free local PostgreSQL backup and restore

Create a custom-format dump in the ignored `backups/` directory:

```powershell
pwsh scripts/backup-postgres.ps1
```

Restore into a new database to prove the dump is readable without replacing
the running app database:

```powershell
pwsh scripts/restore-postgres.ps1 -Path .\backups\signaldesk-YYYYMMDD-HHMMSS.dump -Database signaldesk_restore
```

The restore helper refuses to target `signaldesk` or an existing database.
This covers PostgreSQL only; attachments and Data Protection keys are separate
Compose volumes and need their own copy if you want to test full-machine
recovery. Keep dumps private because they contain application data.

## GitHub features and cost controls

GitHub Actions CI runs on GitHub-hosted runners. Standard runners are free and
unlimited for public repositories; private repositories use the account's
included minutes and may incur charges after that allowance. CodeQL uploads
alerts to GitHub code scanning only for public repositories; private runs keep
SARIF reports as workflow artifacts instead of repeatedly failing uploads when
the feature is unavailable. [GitHub documents runner limits here](https://docs.github.com/en/actions/reference/runners/github-hosted-runners)
and [code-scanning availability here](https://docs.github.com/en/code-security/concepts/code-scanning/code-scanning).

CI still builds and scans the API image, but GHCR publication is disabled by
default. Set repository variable `PUBLISH_CONTAINER_IMAGE` to `true` only when
you want the CI workflow to publish commit and `latest` tags for a future cloud
deployment. This avoids creating registry images during the local-only phase.
The manual Azure workflows remain available for later and are not part of local
staging.

## What CI produces

Every pull request runs the backend restore/build/tests, verifies that the EF
model matches its migrations, builds a self-contained Linux migration bundle,
and runs frontend dependency audit, lint, build, and browser journeys. The API
and background workers are built from one Linux image and scanned for fixable
high or critical OS and library vulnerabilities. The Azure workflows can reuse
that image when you decide to host the project in the cloud.

Pushes to `main` run the same gates. Container image publishing is opt-in via
the repository variable described above. If enabled, CI publishes to GitHub
Container Registry under `ghcr.io/<owner>/<repository>` with commit SHA and
`latest` tags; deployments should use the immutable commit SHA. The migration
bundle and its non-secret `appsettings.json` are uploaded as a workflow
artifact named `signaldesk-efbundle-<commit-sha>`.

## Alternative local container commands

Copy `.env.example` to `.env`, set unique local dependency passwords, and set
`JWT_SIGNING_KEY` to a random value of at least 32 bytes. Start the stack:

```powershell
docker compose --profile application up -d --build
```

The API listens on `http://localhost:5141`; its health endpoint is
`http://localhost:5141/health`. Compose exposes local dependencies on loopback
only. API and worker configuration comes from environment variables. In hosted
environments, supply the equivalent values through the platform's secret and
configuration store instead of using `.env`.

## Production deployment sequence

1. Provision managed PostgreSQL, Redis, RabbitMQ, and OpenSearch with private
   network access, backups, TLS (including HTTPS and WebSocket ingress),
   monitoring, and separate application and migration credentials. Grant the
   runtime identity `USAGE` on the application schema, the required
   `SELECT`/`INSERT`/`UPDATE`/`DELETE` table permissions, and sequence
   `USAGE`/`SELECT`/`UPDATE`; reserve schema ownership and DDL for the
   deployment migration identity.
2. Configure the API and worker with `ConnectionStrings__Postgres`,
   `ConnectionStrings__Redis`, `RabbitMQ__Host`, `RabbitMQ__Port`,
   `RabbitMQ__Username`, `RabbitMQ__Password`, `OpenSearch__Url`,
   `Authentication__Jwt__SigningKey`, `Authentication__Jwt__Issuer`,
   `Authentication__Jwt__Audience`, `Cors__AllowedOrigins__0`, and (if AI is
   enabled) `AI__ApiKey`. Set `ASPNETCORE_ENVIRONMENT=Production`.
3. Back up the database. Download the migration bundle artifact for the exact
   commit being deployed. Run it once in the deployment network, using the
   migration-only database identity and the production connection from the
   platform's secret store:

   ```sh
   ASPNETCORE_ENVIRONMENT=Production \
     ./efbundle --connection "$DEPLOYMENT_MIGRATION_CONNECTION_STRING"
   ```

   Keep `appsettings.json` beside the bundle. Do not put the connection string
   in the image, bundle, command history, or repository. Confirm the bundle
   exits successfully before changing API replicas.
4. Deploy `ghcr.io/<owner>/<repository>:<commit-sha>` and wait for the
   platform's `/health` check. Route traffic only after health checks pass.
5. Keep the prior image SHA and database backup available until the deployment
   has passed its observation window.

Use additive, backward-compatible schema changes where possible: deploy the
schema first, then application code, and remove old schema only in a later
release after all old replicas have drained. Do not make every API replica run
migrations at startup.

The Azure template runs database-polling and queue workers in a separate
Container App with one replica. The API can scale independently to three
replicas and has readiness/liveness probes. The outbox relay and email worker
claim rows in a short transaction with PostgreSQL `FOR UPDATE SKIP LOCKED`, set
a five-minute lease, then release row locks before contacting RabbitMQ or SMTP.
If a worker exits before saving a result, the lease expires and another worker
can retry the message. AI triage serializes duplicate event deliveries with a
transaction-scoped advisory lock. The other scheduled workers remain
single-instance by design until their effects are safe under distributed
leases. Use an OTLP collector endpoint to export traces
and metrics; without the protected GitHub environment variable, the app relies
on Container Apps and Log Analytics console logs and probes.

Azure Container Apps appends its trusted address to `X-Forwarded-For`; the
public Nginx frontend extracts the rightmost platform-provided value and
overwrites `X-SignalDesk-Client-IP`. The API is internal-ingress only and
consumes that proxy-normalized header before rate limiting and audit logging.
Keep that network boundary intact if changing the hosting layout.

## Rollback

If the new API fails its health or smoke checks, stop the rollout and redeploy
the previous known-good image by its commit SHA. Preserve the upgraded schema
unless the migration is explicitly reviewed as reversible and no writes would
be lost. Prefer a forward-fix release for data-bearing schema changes. Before
downgrading a migration, inspect its `Down` operations, take a fresh backup,
coordinate a maintenance window, and get an operator review; migration rollback
can irreversibly delete data. Restore the database backup only when the incident
requires it, after accounting for writes made since that backup.

## Failure drills and recovery

Run these drills against a local disposable stack or an isolated staging
environment. Do not stop shared or production dependencies to test recovery.

### Dependency health and recovery

`GET /health` returns detailed dependency status to internal operators. The
public frontend `/health` route proxies to `/health/ready`, which returns only
the aggregate status. The aggregate endpoint returns `200` only when PostgreSQL, Redis, RabbitMQ,
and OpenSearch are reachable. A failed dependency returns `503` and identifies
the affected check. Use the matching container or managed-service health view
to distinguish a stopped service from an application connection or
authentication problem. Restore service reachability and credentials, then
confirm the check returns `Healthy` before routing traffic.

For the local Compose stack, inspect service state without printing its
environment or secrets:

```powershell
docker compose ps
docker compose logs --tail 100 postgres redis rabbitmq opensearch
Invoke-RestMethod http://localhost:5141/health
```

If RabbitMQ's container is healthy but the API's RabbitMQ check fails, compare
the application's configured host, port, username, and secret reference with
the broker's configured identity in the local secret store. Do not put a
password in a command or incident note. Restart only the API after correcting
its configuration; do not recreate the broker with its persistent data volume.

### Queue delivery and retries

The outbox relay leases claimed rows for five minutes and makes up to three publish attempts. It marks the row
`Failed` after the third broker error; shutdown cancellation leaves it `Pending`
until its lease expires for the next process. Investigate the broker and the row's `ErrorMessage` before
replaying. Replay only a specifically reviewed failed row, in a database
transaction, after confirming its business event was not applied downstream:

```sql
BEGIN;
SELECT "Id", "EventType", "AggregateId", "RetryCount", "ErrorMessage"
FROM outbox_messages
WHERE "Id" = '<reviewed-message-id>' AND "Status" = 'Failed'
FOR UPDATE;

UPDATE outbox_messages
SET "Status" = 'Pending', "RetryCount" = 0, "ErrorMessage" = NULL
WHERE "Id" = '<reviewed-message-id>' AND "Status" = 'Failed';
-- Verify exactly one row was updated, then COMMIT; otherwise ROLLBACK.
COMMIT;
```

Outbox delivery is at-least-once. A repeated `TicketCreated` delivery after a
completed triage is skipped, while a failed triage can be attempted again.
Inspect the AI run and completion event before manual replay.

### AI provider timeout or outage

AI requests use `AI:TimeoutSeconds` (30 seconds by default). The triage worker
makes up to three attempts with two- and four-second back-offs. If all attempts
fail, it stores an `AiRun` with `Status = Failed`, emits no
`AIAnalysisCompleted` event, and acknowledges the queue delivery so it does not
loop indefinitely. Ticket creation and the rest of the support workflow remain
available. Check the AI provider's status, API key reference, worker error logs,
and AI run metrics. Once the provider recovers, an operator can redeliver the
original `TicketCreated` event using approved broker tooling; the application
does not currently expose an AI retry endpoint. Preserve the failed AI run as
an audit record and do not delete it to force another run.

### Local load check

The bounded Node.js load probe exercises a GET endpoint, reports request rate,
status counts, and p50/p95/max latency, and refuses remote hosts unless
explicitly allowed. Run it against a disposable local or staging target only:

```powershell
node scripts/phase15-load-test.mjs --url=http://localhost:5141/ --duration=15 --concurrency=8
```

Use the lightweight root endpoint for an API responsiveness baseline. Exercise
authenticated business routes only with a dedicated staging tenant and test
data; this probe does not claim production capacity or database write
throughput.

### Recovery checklist

1. Capture the health response, trace/correlation ID, worker logs, queue depth,
   and outbox/AI run status without copying secrets or customer content.
2. Restore the failed dependency or correct its secret/network configuration.
3. Confirm health is green and queue/outbox backlog is falling.
4. Replay only individually reviewed failed outbox messages; verify downstream
   idempotency before each replay.
5. If application health does not recover, roll back to the previous immutable
   image SHA using the deployment sequence above. Preserve additive schema
   migrations and prefer a forward fix.

## Later Azure hosting option

CI builds and scans the API/worker and frontend images. If GHCR publishing is
enabled, it publishes immutable commit-SHA tags. The manual staging and production workflows deploy the
Azure Container Apps template in `infrastructure/azure/application.bicep`;
production uses separate resource names and `ASPNETCORE_ENVIRONMENT=Production`.
The production workflow applies EF migrations from the selected deployment
commit before deploying its images. Configure the GitHub `staging` and
`production` environments, Azure OIDC identity, database/service secrets, and
environment approval rules before running these workflows.

Repository configuration alone does not demonstrate a successful staging
deployment, recovery drill, production email delivery, malware scanning, or
authenticated capacity result. During the personal-project phase, use the local
Compose stack for these checks where possible and record what remains
environment-specific. Move to Azure only when public access, uptime, or team
needs justify the cost.
