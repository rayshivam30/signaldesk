using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SignalDesk.Application.Common.Interfaces;

namespace SignalDesk.Api.Hubs;

public sealed class SignalRTicketRealtimePublisher(
    IHubContext<TicketUpdatesHub> hub,
    ILogger<SignalRTicketRealtimePublisher> logger) : ITicketRealtimePublisher
{
    public async Task PublishChangedAsync(Guid organizationId, Guid ticketId, string changeType, CancellationToken cancellationToken = default)
    {
        var update = new { ticketId, changeType, occurredAt = DateTimeOffset.UtcNow };
        try
        {
            await hub.Clients.Group(TicketUpdatesHub.OrganizationGroup(organizationId))
                .SendAsync("TicketChanged", update, cancellationToken);
            await hub.Clients.Group(TicketUpdatesHub.TicketGroup(ticketId))
                .SendAsync("TicketChanged", update, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not broadcast ticket change for {TicketId}; persisted ticket state remains available through the API", ticketId);
        }
    }
}
