# SignalDesk threat model

Last reviewed: 2026-10-04. This first-pass model covers the API, browser client,
tenant data, asynchronous workers, and local Compose dependencies. Revisit it
when adding integrations, file uploads, public customer access, or deployment
infrastructure.

## Assets and trust boundaries

| Asset / boundary | Security concern |
| --- | --- |
| Tenant tickets, messages, customer details, and knowledge content | Cross-tenant reads/writes, unauthorized role access, accidental disclosure |
| User passwords, JWT signing key, refresh-token hashes, database/broker credentials, AI key | Credential theft, token forgery, unauthorized service access |
| Browser to API | Unauthorized requests, oversized input, abusive login/registration, cross-origin access |
| API to PostgreSQL, Redis, RabbitMQ, and OpenSearch | Service compromise, credential reuse, unsafe network exposure |
| Ticket and knowledge text to the AI provider | Prompt injection, disclosure to a configured third party, unsafe generated output |
| Outbox and worker messages | Forged/poisoned events, duplicate delivery, tenant confusion |

## Threats and controls

| ID | Threat | Controls and tests | Status |
| --- | --- | --- | --- |
| SD-SEC-01 | A user changes an object ID or tenant header to read/write another organization's data | Tenant is derived from the signed `tenant_id` claim; EF query filters and write guards scope tenant rows; tenant-isolation and authorization tests run in CI | Mitigated |
| SD-SEC-02 | A support agent reads unpublished internal guidance | Agent list and ID lookups return published articles only; manager/admin article mutations remain policy-protected; query tests cover draft and archived rows | Mitigated |
| SD-SEC-03 | Login/registration abuse or resource exhaustion through large requests | Per-IP login and registration windows, 2 MiB API request-body limit, 16 KiB request-header limit, and explicit large-text validation limits | Mitigated in API; upstream gateway limits still required |
| SD-SEC-04 | Browser framing, MIME sniffing, referrer leakage, or unsafe content execution | API security headers, restrictive API CSP, and HSTS on HTTPS responses; middleware tests cover HTTP and HTTPS behavior | Mitigated |
| SD-SEC-05 | A hostile origin reads authenticated API responses or causes a browser session request | CORS allows only configured origins with credentials; browser access and rotating refresh tokens are HttpOnly cookies; JSON mutation endpoints require preflight; deployment must configure exact origins | Mitigated with deployment-specific trusted-origin configuration |
| SD-SEC-06 | Prompt injection in customer text or retrieved articles influences model instructions | Prompt marks ticket/knowledge values as untrusted, denies tools/actions, and has a prompt-boundary regression test; drafts require agent review before sending | Mitigated; model output remains untrusted |
| SD-SEC-07 | AI provider errors or configuration disclose customer data/API keys in logs or send keys over plaintext | Provider URLs require HTTPS (loopback HTTP is allowed for local development); error logs omit response bodies; API keys are supplied outside source | Mitigated |
| SD-SEC-08 | Committed defaults become usable service credentials | Compose requires local `.env` passwords; API secrets use user secrets or environment configuration; secret setup is documented; CI audits dependency vulnerabilities | Mitigated in current source; rotate any previously deployed credentials |
| SD-SEC-09 | Replayed or malformed async events cause repeated side effects | Outbox retry/dead-letter tests, consumer failure tests, PostgreSQL persistence test, and RabbitMQ envelope contract test | Mitigated; broker TLS and network policy are deployment responsibilities |

## Residual risks and accepted constraints

- Rate limits are process-local and keyed by the direct remote IP. Production
  multi-instance deployments need trusted forwarded-header configuration and
  gateway/WAF limits. Never trust arbitrary client-supplied forwarded headers.
- JWT roles and account status are claims and remain stale until the 15-minute
  access token expires. Refresh token revocation is immediate; already-issued
  access tokens can remain valid for up to 15 minutes after logout.
- AI triage sends ticket content and selected published knowledge to the
  configured provider. Operators must choose an approved provider and account
  terms for their data classification. AI output is a draft and must not trigger
  customer-visible actions without an agent.
- The local Compose stack is for development. Production must use TLS for
  PostgreSQL/RabbitMQ/Redis/OpenSearch, private network exposure, managed
  secrets, backups, and a protected observability deployment.
- Kestrel limits apply to direct API traffic. Any reverse proxy or ingress must
  enforce compatible body, header, connection, and request-rate limits.

## Review checklist

Before a production release, review the residual risks above against the actual
hosting topology, configure exact CORS origins and trusted proxies, verify secret
rotation, and record any accepted risk with an owner and review date.
