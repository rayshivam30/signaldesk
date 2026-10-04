# SignalDesk

SignalDesk is an AI-assisted customer support operations platform. It combines
a React 19/TypeScript SPA with a .NET 10 API and background workers.
PostgreSQL is the source of truth; Redis, RabbitMQ, OpenSearch, and an AI
provider support optional workflows.

## What works today (agent console)

- Multi-tenant organization registration and HttpOnly cookie login with rotating refresh sessions
- Ticket queue with status/priority/agent filtering and full-text search (OpenSearch with Postgres fallback)
- Ticket lifecycle: Open → Assigned → InProgress → Resolved/Closed, with escalation and reopen
- Agent replies, internal notes, real-time updates via SignalR
- SLA deadline tracking (first response + resolution) with monitor worker
- AI triage worker: category, sentiment, urgency, draft reply, knowledge citations
- Knowledge base with versioned articles and semantic search
- Notifications for SLA events
- Tenant-scoped ticket attachments (PDF, PNG, JPEG, and text up to 10 MiB)
- Automatic Resolved → Closed after a configurable idle window
- Ticket volume, SLA, and agent workload analytics
- Admin: users, customers, teams, SLA policies
- Role-based access: OrganizationAdmin, SupportManager, SupportAgent
- Transactional outbox pattern (RabbitMQ) with at-least-once delivery

## Configurable integrations and current limits

- Customer portal accounts are provisioned by an organization admin invitation; unrestricted customer self-registration is not enabled.
- Inbound email requires a provider webhook adapter configured to send the documented signed payload. Outbound notifications require SMTP credentials.
- File uploads enforce size/type/signature checks; malware scanning is not included.
- Analytics are tenant-scoped live aggregates, not a separate warehouse or historical reporting store.
- Performance targets require running the authenticated load probe against dedicated seeded test data; they are not guaranteed by unit tests.
- **Inbound / outbound email** — provider integration is not configured yet

## Prerequisites

- .NET 10 SDK
- Node.js 22 and npm
- Docker Desktop with Docker Compose
- PowerShell 7+ (for the setup script)

---

## Quickstart — one command

The setup script generates secrets when `.env` is absent, starts Docker
dependencies, waits for health checks, applies migrations, builds and starts
the API and frontend containers, and waits for API health:

```powershell
pwsh scripts/setup-local.ps1
```

Open **http://localhost:5173** and sign in with the demo credentials. The
script seeds the demo organization unless `-SkipSeed` is passed. For local
development with hot reload instead, run the API and Vite commands in separate
terminals:

```powershell
# Terminal 1 — API (demo data auto-seeds on first run)
dotnet run --project backend/SignalDesk.Api

# Terminal 2 — Frontend
cd frontend
npm ci
npm run dev
```

The full Docker app serves the frontend on port 5173 and API on port 5141.

### Demo credentials

| Role | Email | Password |
|------|-------|----------|
| Admin | `admin@acme-support.demo` | `Demo@SignalDesk1!` |
| Manager | `manager@acme-support.demo` | `Demo@SignalDesk1!` |
| Agent | `sam@acme-support.demo` | `Demo@SignalDesk1!` |
| Agent | `riley@acme-support.demo` | `Demo@SignalDesk1!` |

Organization slug: **`acme-support`**

Demo data seeds automatically in Development or when `SIGNALDESK_SEED_DEMO=true`.
It creates 3 customers, 7 tickets in every status, an agent reply, and a
published knowledge article. Re-seeding is a no-op when the demo org exists.

---

## Manual setup (step by step)

```powershell
# 1. Environment
Copy-Item .env.example .env
# Edit .env — set unique passwords and a JWT_SIGNING_KEY of ≥ 32 bytes

# Export settings needed by `dotnet ef` and a host-run API (PowerShell)
$env:ConnectionStrings__Postgres = "Host=127.0.0.1;Port=5433;Database=signaldesk;Username=signaldesk;Password=$((Get-Content .env | Where-Object { $_ -match '^POSTGRES_PASSWORD=' }) -replace '^POSTGRES_PASSWORD=', '')"
$env:Authentication__Jwt__SigningKey = (Get-Content .env | Where-Object { $_ -match '^JWT_SIGNING_KEY=' }) -replace '^JWT_SIGNING_KEY=', ''
$env:RabbitMQ__Password = (Get-Content .env | Where-Object { $_ -match '^RABBITMQ_PASSWORD=' }) -replace '^RABBITMQ_PASSWORD=', ''

# 2. Start infrastructure
docker compose up -d

# 3. Apply migrations
dotnet tool restore --tool-manifest backend/.config/dotnet-tools.json
dotnet restore backend/SignalDesk.slnx
dotnet ef database update --project backend/SignalDesk.Infrastructure --startup-project backend/SignalDesk.Api

# 4. Run the API
dotnet run --project backend/SignalDesk.Api

# 5. Run the frontend (separate terminal)
cd frontend
npm ci
npm run dev
```

### First run vs existing volumes

If you already have Docker volumes from a previous install, the Postgres
password in your `.env` must match the one the volume was created with.
If they differ, either update `.env` to match or remove the old volume:

```powershell
docker compose down -v   # ⚠ destroys all data
docker compose up -d
```

### Optional: run the API container

```powershell
docker compose --profile application up -d --build
```

The containerised API listens at `http://localhost:5141`.

### Optional: observability stack

```powershell
docker compose --profile observability up -d
```

Grafana: `http://localhost:3001` (admin / `GRAFANA_ADMIN_PASSWORD` from `.env`). Development API telemetry exports to the local OTLP collector at `http://localhost:4317`.

---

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
npm run test:unit
npm run build
npx playwright install chromium
npm run test:e2e
npm run test:e2e:live  # requires the Compose API at localhost:5141
```

Live PostgreSQL and RabbitMQ integration tests run when
`SIGNALDESK_TEST_POSTGRES` and `SIGNALDESK_TEST_RABBITMQ_HOST` are set;
otherwise xUnit skips them. CI supplies isolated service containers.

---

## Repository layout

```
backend/          .NET 10 solution (API, Application, Domain, Infrastructure)
frontend/         React 19 + TypeScript + Vite SPA
infrastructure/   Local observability (OpenTelemetry, Prometheus, Grafana, Jaeger)
scripts/          Local setup (setup-local.ps1) and load-test probe
docs/             Requirements, API/event contracts, architecture, security ADRs
.github/          CI workflow (build, test, container scan, GHCR publish)
```

## Docs

- [API conventions](docs/api/conventions.md)
- [Architecture overview](docs/architecture/system-architecture.md)
- [Deployment & recovery](docs/deployment.md)
- [Secrets management](docs/security/secrets-management.md)
- [Threat model](docs/security/threat-model.md)
- [Architecture decision records](docs/adr/README.md)
