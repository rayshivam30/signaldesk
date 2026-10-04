namespace SignalDesk.Application.Common.Interfaces;

/// <summary>
/// Contract for running AI triage analysis on a ticket.
/// Implementations call an LLM provider; the abstraction keeps
/// command handlers and the triage worker testable without network calls.
/// </summary>
public interface IAiAnalysisService
{
    /// <summary>
    /// Analyze a ticket and return structured classification results.
    /// Throws on non-retryable provider errors; callers should wrap in a retry policy.
    /// </summary>
    Task<AiTriageResult> AnalyzeTicketAsync(
        AiTriageRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>Input payload sent to the AI provider for triage.</summary>
public sealed record AiTriageRequest(
    Guid TicketId,
    string Subject,
    string Description,
    string CustomerTier,
    string Priority,
    IReadOnlyList<KnowledgeSourceContext>? KnowledgeSources = null);

public sealed record KnowledgeSourceContext(Guid ArticleId, int Version, string Title, string Content);

/// <summary>
/// Structured output extracted from the AI provider response.
/// All fields are nullable — partial results are still persisted.
/// </summary>
public sealed record AiTriageResult(
    string? DetectedCategory,
    string? DetectedSentiment,
    double? UrgencyScore,
    IReadOnlyList<string> KeySummaryPoints,
    string? SuggestedResponseDraft,
    string ModelName,
    string ModelVersion,
    int TokenUsageTotal,
    int LatencyMs,
    string RawResponseJson);
