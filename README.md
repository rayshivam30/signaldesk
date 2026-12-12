# SignalDesk

[![CI](https://github.com/rayshivam30/signaldesk/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/rayshivam30/signaldesk/actions/workflows/ci.yml)
[![CodeQL](https://github.com/rayshivam30/signaldesk/actions/workflows/codeql.yml/badge.svg?branch=main)](https://github.com/rayshivam30/signaldesk/actions/workflows/codeql.yml)

SignalDesk gives support teams a shared ticket queue and customers a portal to follow their requests. Agents can see who owns a ticket, when a reply is due, and what the customer has already been told. Optional AI drafts link back to knowledge articles for review.

[Run locally](#run-locally) · [Demo accounts](#demo-accounts) · [Product tour](#product-tour) · [Development](#development) · [Documentation](#documentation)

![SignalDesk homepage with an interactive sample ticket queue](docs/screenshots/home.png)

## Run locally

You'll need **Docker with Compose**, the **.NET 10 SDK** and **PowerShell 7.2+**. The Docker build includes Node.js. Install Node.js 22 and npm on your host only if you plan to work on the frontend.

From the repository root, run this command in PowerShell.

```powershell
pwsh scripts/setup-local.ps1
```

The script generates secrets in `.env` on first run, starts the services, applies database migrations and checks API health. Keep `.env` out of version control.

| Open | What to try |
| --- | --- |
| [SignalDesk](http://localhost:5173/) | Choose **Try the demo** to filter sample tickets without signing in. |
| [Sign in](http://localhost:5173/login) | Use a demo account below to work with tickets in PostgreSQL. |
| [Mailpit](http://localhost:8025/) | Read local invitations, password resets and ticket replies. The default setup keeps email on your machine. |
| [API health](http://localhost:5141/health) | Check that the API and its dependencies report `Healthy`. |

To stop the stack and keep its named volumes, run `docker compose --profile application down`.

## Demo accounts

Use the organization slug **`acme-support`** and password **`Demo@SignalDesk1!`** with any of these local accounts.

| Role | Email | Start here |
| --- | --- | --- |
| Administrator | `admin@acme-support.demo` | Invite users, review audit events and manage workspace settings. |
| Manager | `manager@acme-support.demo` | Review workload, SLA policies and knowledge articles. |
| Agent | `sam@acme-support.demo` or `riley@acme-support.demo` | Open **My tickets** and try the reply editor. |

The local Vite development server also offers **Fill demo account**. The Compose frontend serves a production build, so enter the values manually there.

<details>
<summary>Getting a 401 when signing in?</summary>

- Use the slug `acme-support`, including the hyphen. The display name is **Acme Support**.
- Use the eye icon to check the final `!` and any spaces copied with the password.
- After five failed attempts, wait for the 15-minute lockout window to expire.
- Demo data is seeded in Development or when `SIGNALDESK_SEED_DEMO=true`. Restarting preserves existing demo accounts and any changed passwords. Use **Forgot password?** and check Mailpit for the reset link.

</details>

> [!IMPORTANT]
> Use these shared accounts only on an isolated local stack. Before exposing the app to users, run outside Development, disable demo seeding and use a database without demo accounts.

## Product tour

![Agent ticket queue with search, SLA filters, priorities and ownership](docs/screenshots/queue.png)

1. **Find a request.** Filter by **Unassigned** or **SLA at risk**, search by customer or ticket number, and save a view in your browser.
2. **Coordinate with the team.** Assign the ticket and start work. Internal notes stay private. Customer replies and internal notes keep separate drafts.
3. **Send a reply.** Use a template or, with AI configured, check the cited articles and edit the suggested response. The agent decides what to send. Inspect the outgoing message in Mailpit.
4. **Follow up as a customer.** An administrator can invite a customer from **Users** by linking a matching customer record. Accept the invitation from Mailpit in a separate browser profile, then open the portal to attach a file, rate a resolution or reply within the default 48-hour reopen window.

[Mobile queue](docs/screenshots/mobile.png) · [Analytics dashboard](docs/screenshots/analytics.png) · [Agent guide](docs/agent-guide.md)

## Development

| Area | Implementation |
| --- | --- |
| [Frontend](frontend/) | React 19, TypeScript, Vite, TanStack Query and Zustand |
| [API and workers](backend/) | ASP.NET Core 10, EF Core, MediatR and SignalR |
| [Local services](docker-compose.yml) | PostgreSQL for durable records, Redis for shared state, RabbitMQ for events and OpenSearch for search |
| [Operations](infrastructure/) | Optional OpenTelemetry, Prometheus, Grafana and Jaeger configuration |

### Frontend with hot reload

After local setup, stop just the Compose frontend to free port 5173. Leave the API and supporting services running.

```powershell
docker compose --profile application stop frontend
Set-Location frontend
npm ci
npm run dev -- --host 127.0.0.1 --strictPort
```

Open [the Vite app](http://127.0.0.1:5173/). Vite proxies `/api` and `/hubs` to the API on port 5141. To return to Compose, stop Vite and run `docker compose --profile application start frontend` from the repository root.

### Validate changes

Run the backend checks from the repository root.

```powershell
dotnet tool restore
dotnet restore backend/SignalDesk.slnx -p:NuGetAudit=true -p:NuGetAuditLevel=high -p:NuGetAuditMode=all '-p:WarningsAsErrors=NU1903%3BNU1904'
dotnet build backend/SignalDesk.slnx --configuration Release --no-restore
dotnet test backend/SignalDesk.slnx --configuration Release --no-build
```

PostgreSQL and RabbitMQ integration tests require a dedicated test database and broker. Set `SIGNALDESK_TEST_POSTGRES` and `SIGNALDESK_TEST_RABBITMQ_HOST` to enable them. See [CI](.github/workflows/ci.yml) for the isolated service configuration. Without those variables, the corresponding tests skip.

Run the frontend checks from `frontend/` with Node.js 22.

```powershell
npm ci
npm audit --audit-level=high
npm run lint
npm run test:unit
npm run build
npx playwright install chromium
npm run test:e2e
```

The standard browser suite mocks API responses. For live tests, use a fresh local development stack with the API and Mailpit running. Stop the Compose frontend so Playwright can start Vite on port 5173. These tests create organizations and send mail to the local inbox.

```powershell
$env:SIGNALDESK_TEST_MAILPIT = 'http://127.0.0.1:8025'
npm run test:e2e:live
```

### Before deployment

- **AI** is optional. Configure the provider, model and API key in the [environment settings](.env.example) after reviewing what customer data may be shared.
- **Email** needs an SMTP relay and a public web URL. Inbound mail requires a provider adapter for the [signed webhook](docs/operator-guide.md).
- **Uploads** require a private ClamAV daemon outside Development. Set `CLAMAV_HOST` and `CLAMAV_PORT`. Back up attachment files and Data Protection keys separately from PostgreSQL.
- **Recovery and load** need a staging rehearsal. The [pilot checklist](docs/pilot-checks.md) records the local checks and remaining deployment work.

## Documentation

| For | Guides |
| --- | --- |
| Support teams | [Agent workflow](docs/agent-guide.md) · [Ticket lifecycle](docs/requirements/ticket-lifecycle.md) |
| Developers | [Frontend](frontend/README.md) · [Architecture](docs/architecture/system-architecture.md) · [Design decisions](docs/adr/README.md) · [API conventions](docs/api/conventions.md) · [Events](docs/events/contracts.md) |
| Operators | [Operations](docs/operator-guide.md) · [Deployment and recovery](docs/deployment.md) · [Secrets](docs/security/secrets-management.md) · [Threat model](docs/security/threat-model.md) |
