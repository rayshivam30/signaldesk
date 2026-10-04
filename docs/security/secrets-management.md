# Secrets management

## Local dependencies

Copy `.env.example` to an ignored `.env` file and replace every `replace-with-...`
value with a unique local password before starting Docker Compose. Compose fails
fast when a required service password is missing. Keep existing volume credentials
stable unless the database, RabbitMQ, or Grafana credential is deliberately rotated.

## Local API development

The API reads .NET user secrets automatically in Development. Initialize them and
set the connection strings, JWT signing key, RabbitMQ password, and optional AI
provider key outside the repository:

```sh
dotnet user-secrets set --project backend/SignalDesk.Api "ConnectionStrings:Postgres" "<local PostgreSQL connection string>"
dotnet user-secrets set --project backend/SignalDesk.Api "RabbitMQ:Password" "<local RabbitMQ password>"
dotnet user-secrets set --project backend/SignalDesk.Api "Authentication:Jwt:SigningKey" "<random value of at least 32 bytes>"
dotnet user-secrets set --project backend/SignalDesk.Api "AI:ApiKey" "<provider key, if AI triage is enabled>"
```

Alternatively, inject values through environment variables using .NET's double
underscore configuration convention, such as `Authentication__Jwt__SigningKey`.
The API fails at startup if its JWT signing key or required service configuration
is missing.

## Deployed environments

Inject each environment's PostgreSQL, RabbitMQ, JWT, and AI secrets from the
hosting platform's secret manager. Do not use `.env`, user secrets, development
passwords, or test keys in production. Configure `Cors__AllowedOrigins__0` with
the exact HTTPS frontend origin(s). Use separate credentials per environment and
rotate them through the hosting platform without committing them.
