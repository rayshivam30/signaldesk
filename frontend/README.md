# SignalDesk frontend

SignalDesk is a React and TypeScript support desk. The Vite app provides
organization registration and sign-in, ticket workflows, knowledge articles,
customer and team administration, SLA policies, and notifications.

## Requirements

- Node.js 22
- npm
- The SignalDesk API running locally (by default at `http://localhost:5141`)

## Development

From this directory, install dependencies and start the Vite development server:

```sh
npm ci
npm run dev
```

Vite proxies `/api` and `/hubs` requests to the API. Set `VITE_API_URL` to use a
different API origin.

## Validation

```sh
npm run lint
npm run build
npm run test:e2e
```

The browser tests use Playwright and mock the API responses. Install Chromium
with `npx playwright install chromium` before running them locally. CI runs lint,
build, and browser tests and uploads the Playwright failure traces.
