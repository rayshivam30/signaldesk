# Domain & Integration Event Contracts

All asynchronous integration messages published across RabbitMQ follow a uniform event envelope conforming to CloudEvents principles.

---

## 1. Global Event Envelope

```json
{
  "eventId": "3c90f23b-5511-477d-bb91-2374e2d4d98a",
  "eventType": "signaldesk.tickets.created.v1",
  "tenantId": "c86e068a-efba-4d1a-9694-df25a589e472",
  "correlationId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "timestamp": "2026-09-29T10:45:00Z",
  "schemaVersion": "1.0",
  "payload": {}
}
```

### Routing Key Convention
```
signaldesk.{bounded_context}.{entity}.{action}.v{version}
Example: signaldesk.tickets.ticket.created.v1
```

---

## 2. Event Payload Contracts

### 2.1 `TicketCreated` (`signaldesk.tickets.ticket.created.v1`)
Published when a new ticket is ingested from any channel.
```json
{
  "ticketId": "7b049688-dc7d-41ae-9a64-773df0fb8aa6",
  "ticketNumber": 1042,
  "customerId": "812fcf45-0d61-460d-85fa-71f66c9ff99a",
  "customerEmail": "alex@acme.com",
  "subject": "Cannot access billing portal",
  "description": "Getting a 403 Forbidden error upon clicking Billing tab.",
  "priority": "High",
  "channel": "Portal",
  "firstResponseDeadline": "2026-09-29T11:45:00Z",
  "resolutionDeadline": "2026-09-30T10:45:00Z",
  "createdAt": "2026-09-29T10:45:00Z"
}
```

### 2.2 `TicketAssigned` (`signaldesk.tickets.ticket.assigned.v1`)
Published when a ticket is assigned or reassigned to a team or agent.
```json
{
  "ticketId": "7b049688-dc7d-41ae-9a64-773df0fb8aa6",
  "ticketNumber": 1042,
  "assignedAgentId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "assignedTeamId": "4a28b037-1234-4567-89ab-cdef01234567",
  "assignedByUserId": "11111111-2222-3333-4444-555555555555",
  "assignedAt": "2026-09-29T10:50:00Z"
}
```

### 2.3 `TicketMessageAdded` (`signaldesk.tickets.message.added.v1`)
Published when a customer message, agent reply, or internal note is committed.
```json
{
  "ticketId": "7b049688-dc7d-41ae-9a64-773df0fb8aa6",
  "messageId": "e22a5789-0b1a-4d43-85f2-959f6e1e69b3",
  "senderType": "Agent",
  "senderUserId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "messageType": "AgentReply",
  "isCustomerVisible": true,
  "body": "Hi Alex, we have refreshed your billing permissions. Could you please check now?",
  "createdAt": "2026-09-29T11:05:00Z"
}
```

### 2.4 `TicketStatusChanged` (`signaldesk.tickets.status.changed.v1`)
Published when a ticket advances through its state machine.
```json
{
  "ticketId": "7b049688-dc7d-41ae-9a64-773df0fb8aa6",
  "ticketNumber": 1042,
  "previousStatus": "InProgress",
  "newStatus": "WaitingForCustomer",
  "changedByUserId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "reason": "Awaiting customer verification",
  "changedAt": "2026-09-29T11:05:00Z"
}
```

### 2.5 `AIAnalysisCompleted` (`signaldesk.ai.analysis.completed.v1`)
Published when the AI background worker completes classification and drafting.
```json
{
  "ticketId": "7b049688-dc7d-41ae-9a64-773df0fb8aa6",
  "aiRunId": "b6a090b8-07e5-4d7a-b9c1-5235f5f74577",
  "detectedCategory": "Billing & Invoicing",
  "detectedSentiment": "Frustrated",
  "urgencyScore": 0.85,
  "keySummaryPoints": [
    "User Alex unable to access billing portal due to 403 error",
    "Company is on Enterprise Tier"
  ],
  "suggestedResponseDraft": "Hello Alex, I've checked your account permissions and restored billing administrator access...",
  "relevantArticleIds": [
    "0f89d023-e18e-4a6c-9407-356b26fb51e8"
  ],
  "latencyMs": 1420
}
```

### 2.6 `SLARiskDetected` (`signaldesk.sla.risk.detected.v1`)
Published when a deadline approaches within warning threshold.
```json
{
  "ticketId": "7b049688-dc7d-41ae-9a64-773df0fb8aa6",
  "ticketNumber": 1042,
  "metric": "FirstResponseTime",
  "deadline": "2026-09-29T11:45:00Z",
  "minutesRemaining": 15,
  "assignedAgentId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "detectedAt": "2026-09-29T11:30:00Z"
}
```

### 2.7 `SLABreached` (`signaldesk.sla.breached.v1`)
Published when a response or resolution deadline is violated.
```json
{
  "ticketId": "7b049688-dc7d-41ae-9a64-773df0fb8aa6",
  "ticketNumber": 1042,
  "metric": "FirstResponseTime",
  "deadline": "2026-09-29T11:45:00Z",
  "breachedAt": "2026-09-29T11:45:01Z",
  "assignedAgentId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "assignedTeamId": "4a28b037-1234-4567-89ab-cdef01234567"
}
```

### 2.8 `NotificationRequested` (`signaldesk.notifications.requested.v1`)
Dispatched to coordinate multi-channel delivery (email, browser push, SignalR).
```json
{
  "notificationId": "4168019b-c403-4f01-9f93-4a11f267a14e",
  "recipientType": "Customer",
  "recipientAddress": "alex@acme.com",
  "channels": ["Email", "PortalNotification"],
  "templateName": "AgentRepliedTemplate",
  "templateData": {
    "ticketNumber": 1042,
    "agentName": "Elena",
    "messagePreview": "Hi Alex, we have refreshed your billing permissions...",
    "ticketUrl": "https://desk.acme.com/portal/tickets/1042"
  },
  "requestedAt": "2026-09-29T11:05:01Z"
}
```

### 2.9 `KnowledgeArticlePublished` (`signaldesk.knowledge.article.published.v1`)
Published after an article is approved and becomes available for retrieval. Consumers use the article ID and version to update rebuildable search projections idempotently.
```json
{
  "articleId": "0f89d023-e18e-4a6c-9407-356b26fb51e8",
  "version": 3,
  "title": "Restoring billing portal access",
  "category": "Billing",
  "publishedAt": "2026-09-29T12:00:00Z",
  "contentReference": "knowledge-articles/0f89d023-e18e-4a6c-9407-356b26fb51e8/3"
}
```

The payload carries a stable content reference rather than duplicating the full article body. Consumers fetch the versioned content through an authorized application boundary. A later edit emits a new version; consumers ignore duplicate or older versions.
