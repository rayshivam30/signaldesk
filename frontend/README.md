# SignalDesk frontend

The frontend is a React 19 and TypeScript single-page app built with Vite. It
covers the agent workflow, including ticket queues and details, knowledge
articles, customer and team administration, SLA policies, and notifications.

## Requirements

- Node.js 22 and npm
- SignalDesk API available at `http://localhost:5141` for integrated use

## Start the development server

From this directory:

```sh
npm ci
npm run dev
```

Vite proxies `/api` and `/hubs` requests to `http://localhost:5141`. Start the
API and its local dependencies by following the [repository setup guide](../README.md#run-locally).

## Checks

```sh
npm audit --audit-level=high
npm run lint
npm run test:unit
npm run build
```

## Browser tests

Install Playwright's Chromium browser once:

```sh
npx playwright install chromium
```

Then run the mocked browser journeys:

```sh
npm run test:e2e
```

These journeys mock API responses and do not need PostgreSQL, Redis, RabbitMQ,
OpenSearch, or AI credentials. For browser tests against a running local API,
use `npm run test:e2e:live`; the Compose API must be available at
`http://localhost:5141`.
