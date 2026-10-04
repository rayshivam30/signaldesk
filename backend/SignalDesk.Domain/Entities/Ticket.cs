using SignalDesk.Domain.Common;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Domain.Entities;

public class Ticket : AuditableEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    public long TicketNumber { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? IdempotencyRequestHash { get; set; }

    public Guid CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public Guid? ParentTicketId { get; set; }
    public Ticket? ParentTicket { get; set; }
    public ICollection<Ticket> FollowUpTickets { get; set; } = new List<Ticket>();

    public Guid? AssignedAgentId { get; set; }
    public User? AssignedAgent { get; set; }

    public Guid? AssignedTeamId { get; set; }
    public Team? AssignedTeam { get; set; }

    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public TicketStatus Status { get; set; } = TicketStatus.Open;
    public TicketPriority Priority { get; set; } = TicketPriority.Medium;

    public DateTimeOffset? FirstResponseDeadline { get; set; }
    public DateTimeOffset? ResolutionDeadline { get; set; }
    public DateTimeOffset? ResolutionSlaPausedAt { get; set; }
    public long ResolutionSlaPausedSeconds { get; set; }
    public DateTimeOffset? FirstRespondedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }

    public uint Version { get; set; }

    public ICollection<TicketMessage> Messages { get; set; } = new List<TicketMessage>();
    public ICollection<TicketEvent> Events { get; set; } = new List<TicketEvent>();
    public ICollection<AiRun> AiRuns { get; set; } = new List<AiRun>();
}
