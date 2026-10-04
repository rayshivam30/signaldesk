namespace SignalDesk.Application.Common.Interfaces;

public interface ITicketRealtimePublisher
{
    Task PublishChangedAsync(Guid organizationId, Guid ticketId, string changeType, CancellationToken cancellationToken = default);
}
