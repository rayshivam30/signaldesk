# SignalDesk

SignalDesk is an AI-assisted customer support operations platform. It combines
a React/TypeScript web application with a .NET 10 API and background workers.
PostgreSQL is the source of truth; Redis, RabbitMQ, OpenSearch, and the AI
provider support optional workflows.

## Repository layout

- `frontend/` — React, TypeScript, Vite, and Playwright browser journeys.
- `backend/` — .NET solution, API, domain/application/infrastructure layers,
  and xUnit tests.
- `infrastructure/` — local observability configuration and dashboards.
- `docs/` — requirements, API/event contracts, architecture, security, and
  operational runbooks.
- `.github/workflows/ci.yml` — backend/frontend CI, migration bundle, and
  container scan/publication.

## Prerequisites

- .NET 10 SDK.
- Node.js 22 and npm.
- Docker Desktop with Docker Compose.

## Start local dependencies

Create a local environment file and replace every placeholder with a unique
local value. Set `JWT_SIGNING_KEY` to a random value of at least 32 bytes if you
will run the API container.

```powershell
Copy-Item .env.example .env
# Edit .env before starting services.
docker compose up -d
```

Compose binds service ports to loopback. PostgreSQL is available on host port
5433. The API and background workers are optional; start them with:

```powershell
docker compose --profile application up -d --build
```

The containerized API listens at `http://localhost:5141`. Check `GET /` for
service information and `GET /health` for PostgreSQL, Redis, RabbitMQ, and
OpenSearch status. A required dependency failure returns HTTP 503. See
[deployment and recovery](docs/deployment.md) before changing a running stack.

## Run the backend on the host

Restore the repository-local Entity Framework tool before using `dotnet ef`:

```powershell
dotnet tool restore
dotnet restore backend/SignalDesk.slnx
dotnet ef database update --project backend/SignalDesk.Infrastructure --startup-project backend/SignalDesk.Api
dotnet run --project backend/SignalDesk.Api
```

Configure the API's database, Redis, RabbitMQ, OpenSearch, and JWT settings
through .NET user secrets or environment variables. Do not commit `.env` or
credentials. See [secrets management](docs/security/secrets-management.md).

## Run the frontend

```powershell
cd frontend
npm ci
npm run dev
```

Vite proxies `/api` and `/hubs` to the local API. Set `VITE_API_URL` to use a
different API origin. The browser tests mock API responses and do not require
working dependency services.

## Verify changes

From the repository root:

```powershell
dotnet tool restore
dotnet restore backend/SignalDesk.slnx
dotnet build backend/SignalDesk.slnx --configuration Release --no-restore
dotnet test backend/SignalDesk.slnx --configuration Release --no-build
```

From `frontend/`:

```powershell
npm ci
npm audit --audit-level=high
npm run lint
npm run build
npx playwright install chromium
npm run test:e2e
```

Live PostgreSQL and RabbitMQ integration tests run when
`SIGNALDESK_TEST_POSTGRES` and `SIGNALDESK_TEST_RABBITMQ_HOST` are configured;
otherwise xUnit reports them as skipped. CI supplies isolated service
containers and restores `dotnet-ef` before running migration checks.

Run a bounded local API responsiveness probe with:

```powershell
node scripts/phase15-load-test.mjs --url=http://localhost:5141/ --duration=15 --concurrency=8
```

The probe defaults to loopback and only allows remote targets with an explicit
`--allow-remote` flag. Use staging and test data for authenticated workflows.

## Current delivery status

Phases 0–15 of the [production roadmap](SignalDesk_Production_Roadmap.pdf)
have exit reviews or delivery notes in `docs/architecture/`. Phase 15 is the
final phase defined in the current roadmap. The [CI/CD and deployment guide](docs/deployment.md)
covers release artifacts, health checks, recovery, and known verification
limits.
