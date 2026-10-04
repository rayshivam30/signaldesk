# Phase 7 — AI Pipeline Exit Review

Reviewed against `SignalDesk_Production_Roadmap.pdf` on 2026-10-04.

## Exit Criteria

- [x] `AIRun` entity is implemented and persisted. Every analysis invocation produces an immutable `AIRun` record in PostgreSQL with inputs, raw output, parsed output, token usage, latency, and status.
- [x] The AI triage worker subscribes to `TicketCreated` events from RabbitMQ, runs classification, and stores the result.
- [x] AI provider failures never block ticket workflows. The worker exhausts 3 retries with exponential back-off; on failure the `AIRun` is saved with `Status="Failed"` and the message is ack'd.
- [x] Human oversight is enforced. The `SuggestedResponseDraft` from the AI is stored in `ParsedOutputJson` and exposed via `GET /api/v1/tickets/{id}/ai-runs` — agents read it but must manually apply it. No AI content is ever dispatched to a customer automatically.
- [x] `AIAnalysisCompleted` outbox event is published on successful triage for downstream consumers.
- [x] Tests cover: successful analysis, parsed output fields, outbox event enqueued, AI failure → Failed run, unknown ticket skip. All 54 tests pass.

## Implemented

### New Entity: `AiRun`

| Field | Type | Description |
| :--- | :--- | :--- |
| `Id` | UUID PK | |
| `OrganizationId` | UUID FK | Tenant scope |
| `TicketId` | UUID FK | Parent ticket |
| `RunType` | varchar(50) | "Triage" or "DraftResponse" |
| `ModelName` | varchar(100) | e.g. "gpt-4o-mini" |
| `ModelVersion` | varchar(50) | Provider-returned model version |
| `PromptInputsJson` | jsonb | Prompt context sent to model |
| `RawOutputJson` | jsonb | Raw provider response |
| `ParsedOutputJson` | jsonb | Structured: category, sentiment, urgency, summary, draft |
| `TokenUsageTotal` | int | Total tokens billed |
| `LatencyMs` | int | Round-trip latency |
| `Status` | varchar(50) | "Completed", "Failed", "PartialFailure" |
| `ErrorMessage` | text | Set on failure |
| `CreatedAt` | timestamptz | Immutable creation time |

### New Components

| Component | Location | Purpose |
| :--- | :--- | :--- |
| `IAiAnalysisService` | `Application/Common/Interfaces` | Provider-agnostic analysis contract |
| `AiTriageRequest/Result` | `Application/Common/Interfaces` | Input/output records |
| `OpenAiAnalysisService` | `Infrastructure/AI` | OpenAI Chat Completions implementation |
| `AiOptions` | `Infrastructure/AI` | BaseUrl, ApiKey, Model, MaxTokens, TimeoutSeconds |
| `AiTriageWorker` | `Infrastructure/AI` | `BackgroundService`; RabbitMQ consumer for `TicketCreated` |
| `GetTicketAiRunsQuery` | `Application/Features/Tickets/Queries` | Returns AI runs for a ticket |
| `AiRunDto` | `Application/Features/Tickets/DTOs` | API response shape |

### New API Endpoint

| Method | Route | Auth | Description |
| :--- | :--- | :--- | :--- |
| GET | `/api/v1/tickets/{id}/ai-runs` | SupportStaff | Retrieve all AI analysis runs for a ticket, newest first |

### AI Prompt Design

The system prompt instructs the model to return a strict JSON object with five fields: `detectedCategory`, `detectedSentiment` (enum), `urgencyScore` (0–1 float), `keySummaryPoints` (array), and `suggestedResponseDraft`. Temperature is set to 0.2 for deterministic output. If the JSON cannot be parsed, the raw response is still stored and `ParsedOutputJson` is `{}` (PartialFailure path).

### Migration

`AddAiRuns` migration creates the `ai_runs` table with indexes on `(organization_id, ticket_id)` and `(organization_id, created_at)`.

## Verification

- `dotnet test backend\SignalDesk.Tests\SignalDesk.Tests.csproj -m:1` — passed (**54 tests**, up from 49).
- `dotnet build backend\SignalDesk.slnx` — succeeded, zero warnings.
- `dotnet ef migrations add AddAiRuns` — migration generated cleanly.

## Configuration

Supply `AI__ApiKey` via environment variable in non-development environments:

```json
{
  "AI": {
    "BaseUrl": "https://api.openai.com/v1",
    "ApiKey": "",
    "Model": "gpt-4o-mini",
    "MaxTokens": 1024,
    "TimeoutSeconds": 30
  }
}
```

Never store a real API key in `appsettings.json` — inject via `AI__ApiKey` environment variable or a secrets vault.

**Result: Phase 7 exit criteria are met. The AI triage pipeline is operational with full fault tolerance and human-oversight enforcement.**
