# Deployment and CI/CD

## What CI produces

Every pull request runs the backend restore/build/tests, verifies that the EF
model matches its migrations, builds a self-contained Linux migration bundle,
and runs frontend dependency audit, lint, build, and browser journeys. The API
and hosted background workers are built as one Linux container image and scanned
for fixable high or critical OS and library vulnerabilities.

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
   network access, backups, TLS (including HTTPS and WebSocket ingress), monitoring, and separate application and
   migration credentials.
2. Configure the hosted API with `ConnectionStrings__Postgres`,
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

## Rollback

If the new API fails its health or smoke checks, stop the rollout and redeploy
the previous known-good image by its commit SHA. Preserve the upgraded schema
unless the migration is explicitly reviewed as reversible and no writes would
be lost. Prefer a forward-fix release for data-bearing schema changes. Before
downgrading a migration, inspect its `Down` operations, take a fresh backup,
coordinate a maintenance window, and get an operator review; migration rollback
can irreversibly delete data. Restore the database backup only when the incident
requires it, after accounting for writes made since that backup.

## Hosting provider boundary

The repository now builds and scans a deployable API/worker image and publishes
it to GHCR. No cloud resources or automatic production deployment are created
by this workflow. Select a hosting provider, region, and public ingress/domain
before adding provider-specific infrastructure-as-code or a deploy job. Keep
production deployment approval separate from build and package publication.
