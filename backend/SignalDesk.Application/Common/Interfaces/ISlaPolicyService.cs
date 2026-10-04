using SignalDesk.Domain.Enums;

namespace SignalDesk.Application.Common.Interfaces;

public interface ISlaPolicyService
{
    (DateTimeOffset FirstResponseDeadline, DateTimeOffset ResolutionDeadline) GetDeadlines(
        TicketPriority priority,
        string customerTier,
        DateTimeOffset createdAt);
}
