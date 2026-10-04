# SignalDesk frontend

The React and TypeScript web app supports organization registration and sign-in,
ticket workflows, knowledge articles, customer and team administration, SLA
policies, and notifications.

## Requirements

- Node.js 22 and npm.
- SignalDesk API at `http://localhost:5141` for integrated development.

## Development

From this directory:

```sh
npm ci
npm run dev
```

Vite proxies `/api` and `/hubs` to the API. Set `VITE_API_URL` to use a
different API origin. The web app uses the API for authentication and ticket
data; run the local dependency stack and API using the instructions in the
[repository README](../README.md).

## Validation

```sh
npm audit --audit-level=high
npm run lint
npm run build
npx playwright install chromium
npm run test:e2e
```

The Playwright browser journeys mock API responses, so they can run without
PostgreSQL, Redis, RabbitMQ, OpenSearch, or AI credentials. CI runs dependency
audit, lint, production build, and the browser journeys, then uploads test
results when available.
