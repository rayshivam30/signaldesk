using SignalDesk.Domain.Common;

namespace SignalDesk.Domain.Entities;

public class Customer : AuditableEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    public string Email { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Tier { get; set; } = "Standard"; // Standard, Premium, Enterprise

    public ICollection<Ticket> Tickets { get; set; } = new List<Ticket>();
}
