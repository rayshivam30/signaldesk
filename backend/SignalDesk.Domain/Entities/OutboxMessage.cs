using SignalDesk.Domain.Common;

namespace SignalDesk.Domain.Entities;

public class OutboxMessage : BaseEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string AggregateType { get; set; } = string.Empty;
    public string AggregateId { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public string? TraceParent { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string Status { get; set; } = "Pending"; // "Pending", "Processed", "Failed"
    public int RetryCount { get; set; } = 0;
    public string? ErrorMessage { get; set; }
    public Guid? ClaimToken { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; set; }
}
