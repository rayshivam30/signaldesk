# SignalDesk

AI-Powered Customer Support Operations Platform.

## Tech Stack

### Frontend
- React
- TypeScript
- Vite

### Backend 
- C#
- ASP.NET Core
- .Net 10

### Infrastructure
- PostgreSQL
- Redis
- RabbitMQ
- OpenSearch

### AI
- LLM API
- Embeddings
- RAG

## Project Structure 

- 'frontend/' - React application
- 'backend/' - ASP.NET Core application
- 'infrastructure/' - local infrastructure configuration
- 'docs/' - engineering documentation
- '.github/' - CI/CD configuration

## Development

### Prerequisites

- .NET 10 SDK
- Docker Compose
- Node.js 20 or newer for the frontend

### Start local dependencies

Copy the sample environment file and replace its placeholders with unique local
passwords. Then start PostgreSQL, Redis, RabbitMQ, and OpenSearch:

```powershell
Copy-Item .env.example .env
# Edit .env and replace each `replace-with-...` value.
docker compose up -d
```

Compose binds dependency ports to loopback only. PostgreSQL is published on host
port `5433` to avoid collisions with a local PostgreSQL installation. Configure
API connection strings and signing keys through .NET user secrets before
migrating the database or starting the API; see
[secrets management](docs/security/secrets-management.md).

To run the API and its background workers in a container instead, set
`JWT_SIGNING_KEY` in `.env` and run
`docker compose --profile application up -d --build`. The container listens at
`http://localhost:5141`. See [deployment and rollback](docs/deployment.md) for
the CI artifacts and production release sequence.

### Apply database migrations

From the repository root, restore the local EF tool and apply the migrations:

```powershell
dotnet tool restore
dotnet ef database update --project backend/SignalDesk.Infrastructure --startup-project backend/SignalDesk.Api
```

EF Core records applied migration IDs in `__EFMigrationsHistory`, so rerunning `database update` is safe and applies only pending migrations.

### Run the API

```powershell
dotnet run --project backend/SignalDesk.Api
```

The API listens on `http://localhost:5141` in the Development launch profile. Check `GET /` for service information, `GET /health` for dependency status, and `GET /openapi/v1.json` for the development OpenAPI document. Health status is `Unhealthy` with HTTP 503 when a required dependency is unavailable.

### Identity and access

Create an organization and its first administrator with `POST /api/v1/auth/register-organization`, then sign in with `POST /api/v1/auth/login`. Send the returned JWT as `Authorization: Bearer <token>` for protected endpoints. Ticket routes require a support role; creating tenant users requires `OrganizationAdmin`. See [API conventions](docs/api/conventions.md) for request details and [the Phase 4 review](docs/architecture/phase-4-exit-review.md) for the security model.

### Build and test

```powershell
dotnet test backend/SignalDesk.slnx
```

### Run the frontend

```powershell
cd frontend
npm ci
npm run dev
```
