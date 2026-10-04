using SignalDesk.Domain.Common;

namespace SignalDesk.Domain.Entities;

/// <summary>
/// Immutable audit record of a single AI analysis or drafting invocation.
/// Never updated after creation — corrections produce a new AIRun.
/// </summary>
public class AiRun : BaseEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    public Guid TicketId { get; set; }
    public Ticket? Ticket { get; set; }

    /// <summary>Stable outbox correlation id used to deduplicate competing deliveries.</summary>
    public string? EventId { get; set; }

    /// <summary>
    /// "Triage" = initial classification run; "DraftResponse" = reply drafting.
    /// </summary>
    public string RunType { get; set; } = "Triage";

    public string ModelName { get; set; } = string.Empty;
    public string ModelVersion { get; set; } = string.Empty;

    /// <summary>JSON-serialized inputs sent to the model (prompt, context).</summary>
    public string PromptInputsJson { get; set; } = "{}";

    /// <summary>Raw JSON response received from the model API.</summary>
    public string RawOutputJson { get; set; } = "{}";

    /// <summary>Structured parsed result extracted from the raw output.</summary>
    public string ParsedOutputJson { get; set; } = "{}";

    public int TokenUsageTotal { get; set; }
    public int LatencyMs { get; set; }

    /// <summary>"Completed", "Failed", "PartialFailure"</summary>
    public string Status { get; set; } = "Completed";

    public string? ErrorMessage { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
