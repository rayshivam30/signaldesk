using SignalDesk.Domain.Common;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Domain.Entities;

public class User : AuditableEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.SupportAgent;
    public string Status { get; set; } = "Active";
    public bool MfaEnabled { get; set; }
    public string? ProtectedMfaSecret { get; set; }

    public Guid? TeamId { get; set; }
    public Team? Team { get; set; }

    public Guid? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public ICollection<Ticket> AssignedTickets { get; set; } = new List<Ticket>();
}
