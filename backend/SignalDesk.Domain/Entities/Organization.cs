using SignalDesk.Domain.Common;

namespace SignalDesk.Domain.Entities;

public class Organization : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Status { get; set; } = "Active";
    /// <summary>
    /// IANA timezone identifier (e.g. "Asia/Kolkata", "America/New_York").
    /// Defaults to UTC. Agents see SLA deadlines formatted in this zone.
    /// </summary>
    public string Timezone { get; set; } = "UTC";

    public ICollection<User> Users { get; set; } = new List<User>();
    public ICollection<Team> Teams { get; set; } = new List<Team>();
    public ICollection<Customer> Customers { get; set; } = new List<Customer>();
    public ICollection<Ticket> Tickets { get; set; } = new List<Ticket>();
    public ICollection<SlaPolicy> SlaPolicies { get; set; } = new List<SlaPolicy>();
}
