# Deployment and CI/CD

## What CI produces

Every pull request runs the backend restore/build/tests, verifies that the EF
model matches its migrations, builds a self-contained Linux migration bundle,
and runs frontend dependency audit, lint, build, and browser journeys. The API
and background workers are built from one Linux image and scanned for fixable
high or critical OS and library vulnerabilities. Azure deploys the API and
workers as separate Container Apps from that image.

Pushes to `main` run the same gates. If they pass, CI publishes the image to
GitHub Container Registry under `ghcr.io/<owner>/<repository>` with the commit
SHA and `latest` tags. Deployments should use the immutable commit SHA tag. The
migration bundle and its non-secret `appsettings.json` are uploaded as a
workflow artifact named `signaldesk-efbundle-<commit-sha>`.

## Local container run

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

## Hosting provider boundary

CI builds and scans the API/worker and frontend images and publishes immutable
commit-SHA tags to GHCR. The manual staging and production workflows deploy the
Azure Container Apps template in `infrastructure/azure/application.bicep`;
production uses separate resource names and `ASPNETCORE_ENVIRONMENT=Production`.
The production workflow applies EF migrations from the selected deployment
commit before deploying its images. Configure the GitHub `staging` and
`production` environments, Azure OIDC identity, database/service secrets, and
environment approval rules before running these workflows.

Repository configuration alone does not demonstrate a successful staging
deployment, recovery drill, production email delivery, malware scanning, or
authenticated capacity result. Record those results from the real target
environment before treating the service as production-ready.
