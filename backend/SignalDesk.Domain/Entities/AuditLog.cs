using SignalDesk.Domain.Common;

namespace SignalDesk.Domain.Entities;

public class AuditLog : BaseEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Guid? UserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string ResourceType { get; set; } = string.Empty;
    public string ResourceId { get; set; } = string.Empty;
    public string DetailsJson { get; set; } = "{}";
    public string IpAddress { get; set; } = string.Empty;

    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
}
