using SignalDesk.Domain.Common;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Domain.Entities;

public class SlaPolicy : AuditableEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }
    public string CustomerTier { get; set; } = "Standard";
    public TicketPriority Priority { get; set; }
    public int FirstResponseMinutes { get; set; }
    public int ResolutionMinutes { get; set; }
}
