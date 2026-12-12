# SignalDesk local pilot

## What changed

- The workspace uses locally bundled Inter, a new logo, a responsive navigation rail and route-level code splitting. Agents can save filters in the current browser, switch queues, search, download the current page or selection as JSON, and start or assign multiple tickets. Bulk actions report failed tickets separately.
- Agent replies and internal notes maintain separate drafts per account, ticket and browser tab. Signing out clears drafts. Reply templates and AI suggestions insert editable text. An agent still chooses whether to send it.
- Administrators can manage access, change timezones, review audit events and choose a review interval for closed tickets. The default review interval is 365 days since the last update. The review lists the oldest 100 eligible tickets. It never deletes records. Managers can update the timezone.
- Customers can choose a priority, upload a file to their own open request after submission, rate resolved requests and reply to reopen within the configured window. Staff attachments remain private. The default reopen and auto-close window is 48 hours.
- Reply mail includes a portal link and accepts previously queued camel-case payloads. Operators should review existing failed rows before replay to avoid duplicate mail.
- AI metrics show total tokens, runs, customer ratings, draft edits and agent votes for 30 days. The usefulness percentage is the share of positive votes, not an independent accuracy measurement. The optional cost estimate uses the operator's blended USD per million tokens.

## Verification on 12 December 2026

Local Windows host with .NET 10, Node 22, headless Chromium, PostgreSQL 18, RabbitMQ 4, Redis 8, OpenSearch 3 and Mailpit. Verification used independent disposable containers, a migrated database and synthetic organizations. Existing Compose data was left in place.

The backend Release build, frontend production build, lint and Compose validation passed. The test runs passed 117 backend tests, 59 frontend unit tests, 7 browser tests using mocked responses and 3 browser journeys against the local API.

The live browser scenario creates an organization, delivers and accepts an invitation, selects a customer, creates a ticket, starts work and checks that an old assignment version gets 409. It sends an internal note and a public reply, checks the captured email and portal link, resolves with quoted multiline notes, signs in as the customer, checks note privacy, rates the request, attaches a text file and reopens the ticket through a customer follow-up. Two other live journeys cover registration and the API lifecycle.

A separate access check verified that disabling an account rejected its next authenticated ticket request with 401, produced an audit event and persisted a 120-day review interval for the test tenant.

### Local timing baseline

The existing authenticated probe ran 20 sequential iterations in a dedicated test organization during implementation. The numbers include client-side request timing. SignalR latency uses the probe's update-to-event timer. The sample does not establish capacity under concurrent load.

| Operation | Samples | Median ms | p95 ms | Maximum ms |
| --- | ---: | ---: | ---: | ---: |
| Create | 20 | 25.15 | 39.94 | 154.93 |
| List | 20 | 17.62 | 33.67 | 86.51 |
| Reply | 20 | 26.81 | 43.95 | 143.08 |
| SignalR | 20 | 25.78 | 42.57 | 131.88 |

### Restore exercise

A custom-format PostgreSQL dump was restored to a separate database. The source and restore each contained 30 tickets, 29 messages, 2 attachment records and 56 outbox records. Both restored SHA-256 values matched the original test files. The dump does not contain file bytes or Data Protection keys. Back those up separately and rehearse their restoration before production.

## Repeating the checks

1. Use the [local setup](../README.md) with isolated development data, Mailpit and background workers enabled. Configure the frontend origin used by Playwright. The local Vite server uses 127.0.0.1 on port 5173.
2. In the frontend directory, run `npm run lint`, `npm run build`, `npm run test:unit` and `npm run test:e2e`. The mocked tests include automated accessibility checks and a same-tab account switch.
3. Set `SIGNALDESK_TEST_MAILPIT` to the local Mailpit URL and run `npm run test:e2e:live` on a fresh stack. The mail scenario skips without that variable. Use the live suite only with an isolated local SMTP sink. The API limits organization registrations to five per hour per source.
4. Use the [deployment guide](deployment.md) for the authenticated probe and the PostgreSQL backup scripts. Integration tests require a separate test database and broker settings.

## Before an external pilot

- Set the public web URL, allowed origins, HTTPS, SMTP credentials and signed inbound provider integration. The local SMTP sink never sends external email. Decide how to handle unknown senders and closed threads.
- Configure a private ClamAV daemon for uploads via `Attachments:ScannerHost` and `Attachments:ScannerPort` or the Compose variables in the example environment. Outside Development, missing or unavailable scanning blocks uploads. Local development without a scanner only checks file metadata and signature. A live scanner was not exercised.
- Use a persistent shared attachment volume and shared Data Protection keys across replicas. The current attachment store is filesystem-based. Managed object storage and automatic deletion policies remain deployment work.
- Configure an AI provider and optional blended cost rate only after reviewing which support data can be shared. Source links and draft insertion were tested with fixtures. Evaluate model results on representative examples before relying on them.
- Choose a public deployment target and pilot team, verify rollback, and run concurrent workloads against staging. No external infrastructure was provisioned and no real users were invited.
