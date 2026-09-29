# Product Discovery & Requirements (Phase 1)

This directory contains the core product discovery artifacts, specifications, and business rules defining the foundations for **SignalDesk**.

---

## Deliverables Index

1. [**Personas & User Journeys**](file:///d:/signaldesk/docs/requirements/personas-and-journeys.md)
   * Detailed breakdown of Sarah (Org Admin), Marcus (Support Manager), Elena (Support Agent), and Alex (Customer).
   * Core end-to-end user journeys, touchpoints, and failure mitigations.

2. [**Ticket Lifecycle & Ubiquitous Language**](file:///d:/signaldesk/docs/requirements/ticket-lifecycle.md)
   * Domain glossary and vocabulary.
   * Mermaid state diagram: `Open` $\rightarrow$ `Assigned` $\rightarrow$ `InProgress` $\rightarrow$ `WaitingForCustomer` $\rightarrow$ `Resolved` $\rightarrow$ `Closed`.
   * Complete state transition matrix, invariants, and guard conditions.

3. [**Product Requirements Document (PRD)**](file:///d:/signaldesk/docs/requirements/prd.md)
   * Functional requirements (Multi-tenancy, Ticket operations, SLA engine, AI pipeline, Real-time SignalR, OpenSearch).
   * Non-functional requirements (p95 latency, resilience, graceful degradation, data isolation).
   * Phased delivery scope: MVP (Phases 1–5), Distributed & AI (Phases 6–10), Hardening (Phases 11–15).

4. [**First Vertical Slice Acceptance Criteria**](file:///d:/signaldesk/docs/requirements/first-slice-acceptance-criteria.md)
   * Gherkin scenarios for the initial end-to-end slice (*Create ticket $\rightarrow$ Assign agent $\rightarrow$ Reply to customer $\rightarrow$ Mark resolved*).
   * Optimistic concurrency conflict validation.

5. [**Assumptions & Open Questions**](file:///d:/signaldesk/docs/requirements/assumptions-and-open-questions.md)
   * Explicit business rules and assumptions (e.g. SLA clock behavior, human-in-the-loop AI safeguard).
   * Decision log addressing key edge cases and architecture questions.

---

## Phase 1 Exit Criteria Checklist

- [x] **Every MVP feature has a user outcome**: Captured across personas and PRD.
- [x] **Ambiguous rules are documented as questions/assumptions**: Logged in `assumptions-and-open-questions.md`.
- [x] **First vertical slice is small enough to finish**: Constrained to the 4 core lifecycle operations in `first-slice-acceptance-criteria.md`.
