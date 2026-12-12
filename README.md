# SignalDesk

SignalDesk is an AI-assisted customer support operations platform. The web app
uses React 19, TypeScript, and Vite; the API and background workers use .NET 10.
PostgreSQL is the system of record, with Redis, RabbitMQ, and OpenSearch backing
supporting workflows. AI features depend on an external provider configuration.

## Product scope

The current agent console includes:

- Organization registration, cookie-based sign-in, and rotating refresh sessions.
- Tenant-scoped ticket queues, search, assignment, escalation, resolution, and
  reopening.
- Agent replies, internal notes, and real-time updates through SignalR.
- SLA tracking, notifications, and ticket and workload analytics.
- AI-assisted triage and reply drafts, plus a versioned knowledge base with
  semantic search.
- Customer and team administration, role-based access, and tenant-scoped
  attachments.
- Transactional outbox delivery through RabbitMQ, with at-least-once semantics.

## Current boundaries

- Customer accounts are created through organization-admin invitations;
  unrestricted customer self-registration is not available.
- Inbound email needs a provider webhook adapter for the documented signed
  payload. Outbound email needs SMTP configuration.
- Uploads validate size, type and file signature. Outside Development, configure
  a private ClamAV daemon using CLAMAV_HOST and CLAMAV_PORT before uploading.
  Development skips the daemon only when no scanner is configured.
- Analytics are live tenant-scoped aggregates, not a historical warehouse.
- Performance targets need to be measured with the authenticated load probe and
  dedicated seeded data; unit tests alone do not establish them.

## Run locally

### Requirements

- .NET 10 SDK
- Node.js 22 and npm
- Docker Desktop with Docker Compose
- PowerShell 7 or later

### Full local application

From the repository root, run:

```powershell
pwsh scripts/setup-local.ps1
```

The script creates local secrets when needed, starts the Compose stack, waits
for service health, applies database migrations, and starts the API and web app.
Open [http://localhost:5173](http://localhost:5173). The API is available at
`http://localhost:5141`. Outbound email is captured locally by Mailpit at
[http://localhost:8025](http://localhost:8025); it does not send real email.
This local Compose stack is the project's no-hosting-cost staging environment.

The Development seed creates a demo organization and sample data. Sign in with
one of these demo-only accounts:

| Role | Email | Password |
| --- | --- | --- |
| Admin | `admin@acme-support.demo` | `Demo@SignalDesk1!` |
| Manager | `manager@acme-support.demo` | `Demo@SignalDesk1!` |
| Agent | `sam@acme-support.demo` | `Demo@SignalDesk1!` |
| Agent | `riley@acme-support.demo` | `Demo@SignalDesk1!` |

Organization slug: `acme-support`. These credentials are for local demo use
only. Demo seeding is enabled in Development or with
`SIGNALDESK_SEED_DEMO=true`.

### Host-based development

For frontend development, start the local API and dependencies first using the
setup instructions above, then run Vite in another terminal:

```powershell
Set-Location frontend
npm ci
npm run dev
```

Vite proxies `/api` and `/hubs` to `http://localhost:5141`. See the
[frontend README](frontend/README.md) for frontend-specific commands.

## Validate changes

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
```

The standard Playwright browser journeys mock API responses. Live browser tests
are available with `npm run test:e2e:live` and require the Compose API at
`localhost:5141`. PostgreSQL and RabbitMQ integration tests run when
`SIGNALDESK_TEST_POSTGRES` and `SIGNALDESK_TEST_RABBITMQ_HOST` are configured;
otherwise xUnit skips them.

For local load and recovery exercises, see the [free-first deployment and
recovery guide](docs/deployment.md). It includes a bounded k6 read test and
PostgreSQL dump/restore scripts.

### Workspace and pilot checks

The [pilot checklist](docs/pilot-checks.md) covers session isolation, agent and
customer flows, file storage, reporting, and the local verification results.
To include invitation and reply delivery in the live Playwright suite, set
`SIGNALDESK_TEST_MAILPIT` to the isolated Mailpit URL (normally
`http://127.0.0.1:8025`) and run the suite against a fresh development stack.

## Repository map

| Path | Contents |
| --- | --- |
| `backend/` | .NET solution: API, Application, Domain, and Infrastructure projects |
| `frontend/` | React and TypeScript single-page application |
| `infrastructure/` | Local OpenTelemetry, Prometheus, Grafana, and Jaeger configuration |
| `scripts/` | Local setup and authenticated load-test probe |
| `docs/` | Product requirements, API and event contracts, architecture, and operations docs |
| `.github/workflows/` | CI, security scanning, and deployment workflows |

## Documentation

- [Architecture overview](docs/architecture/system-architecture.md)
- [API conventions](docs/api/conventions.md)
- [Event contracts](docs/events/contracts.md)
- [Deployment and recovery](docs/deployment.md)
- [Secrets management](docs/security/secrets-management.md)
- [Threat model](docs/security/threat-model.md)
- [Architecture decision records](docs/adr/README.md)
