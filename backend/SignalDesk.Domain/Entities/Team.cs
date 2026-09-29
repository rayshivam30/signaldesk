using SignalDesk.Domain.Common;

namespace SignalDesk.Domain.Entities;

public class Team : AuditableEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public ICollection<User> Members { get; set; } = new List<User>();
    public ICollection<Ticket> AssignedTickets { get; set; } = new List<Ticket>();
}
