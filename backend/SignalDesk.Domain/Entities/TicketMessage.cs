using SignalDesk.Domain.Common;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Domain.Entities;

public class TicketMessage : BaseEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    public Guid TicketId { get; set; }
    public Ticket? Ticket { get; set; }

    public Guid? SenderUserId { get; set; }
    public User? SenderUser { get; set; }

    public string SenderType { get; set; } = "Agent"; // "Customer", "Agent", "System"
    public MessageType MessageType { get; set; } = MessageType.AgentReply;
    public bool IsCustomerVisible { get; set; } = true;
    public string Body { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public string? IdempotencyRequestHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
