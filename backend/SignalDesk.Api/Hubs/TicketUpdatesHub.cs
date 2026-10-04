using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;

namespace SignalDesk.Api.Hubs;

[Authorize(Policy = "SupportStaff")]
public sealed class TicketUpdatesHub(IApplicationDbContext db, ITenantContext tenantContext) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var organizationId = GetOrganizationId();
        tenantContext.SetTenant(organizationId);
        await Groups.AddToGroupAsync(Context.ConnectionId, OrganizationGroup(organizationId));
        await base.OnConnectedAsync();
    }

    public async Task JoinTicket(Guid ticketId)
    {
        tenantContext.SetTenant(GetOrganizationId());
        if (ticketId == Guid.Empty || !await db.Tickets.AsNoTracking().AnyAsync(t => t.Id == ticketId, Context.ConnectionAborted))
            throw new HubException("Ticket was not found in your organization.");
        await Groups.AddToGroupAsync(Context.ConnectionId, TicketGroup(ticketId), Context.ConnectionAborted);
    }

    public Task LeaveTicket(Guid ticketId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, TicketGroup(ticketId), Context.ConnectionAborted);

    internal static string OrganizationGroup(Guid id) => $"organization:{id:N}";
    internal static string TicketGroup(Guid id) => $"ticket:{id:N}";

    private Guid GetOrganizationId()
    {
        var value = Context.User?.FindFirst("tenant_id")?.Value;
        if (!Guid.TryParse(value, out var id) || id == Guid.Empty)
            throw new HubException("A valid organization claim is required.");
        return id;
    }
}
