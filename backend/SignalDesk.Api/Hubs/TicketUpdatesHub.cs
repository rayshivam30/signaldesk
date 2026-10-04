using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;

namespace SignalDesk.Api.Hubs;

[Authorize(Policy = "SupportStaff")]
public sealed class TicketUpdatesHub(IApplicationDbContext db, ITenantContext tenantContext, AgentPresenceTracker presence) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var organizationId = GetOrganizationId();
        tenantContext.SetTenant(organizationId);
        await Groups.AddToGroupAsync(Context.ConnectionId, OrganizationGroup(organizationId));
        await Clients.Caller.SendAsync("PresenceSnapshot", presence.GetOnlineUserIds(organizationId));
        if (TryGetUser(out var userId) && presence.Connect(organizationId, userId, Context.ConnectionId))
            await Clients.Group(OrganizationGroup(organizationId)).SendAsync("PresenceChanged", new { userId, displayName = Context.User?.Identity?.Name, isOnline = true });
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

    public async Task SetTyping(Guid ticketId, bool isTyping)
    {
        var organizationId = GetOrganizationId();
        tenantContext.SetTenant(organizationId);
        if (ticketId == Guid.Empty || !await db.Tickets.AsNoTracking().AnyAsync(ticket => ticket.Id == ticketId, Context.ConnectionAborted))
            throw new HubException("Ticket was not found in your organization.");
        if (!TryGetUser(out var userId)) throw new HubException("A valid user claim is required.");
        await Clients.Group(TicketGroup(ticketId)).SendAsync("TypingChanged", new
        {
            ticketId,
            userId,
            displayName = Context.User?.Identity?.Name ?? "An agent",
            isTyping
        }, Context.ConnectionAborted);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (TryGetUser(out var userId) && TryGetOrganizationId(out var organizationId) && presence.Disconnect(organizationId, userId, Context.ConnectionId))
        {
            await Clients.Group(OrganizationGroup(organizationId)).SendAsync("PresenceChanged", new { userId, isOnline = false });
        }
        await base.OnDisconnectedAsync(exception);
    }

    internal static string OrganizationGroup(Guid id) => $"organization:{id:N}";
    internal static string TicketGroup(Guid id) => $"ticket:{id:N}";

    private Guid GetOrganizationId()
    {
        var value = Context.User?.FindFirst("tenant_id")?.Value;
        if (!Guid.TryParse(value, out var id) || id == Guid.Empty)
            throw new HubException("A valid organization claim is required.");
        return id;
    }

    private bool TryGetUser(out Guid id) => Guid.TryParse(
        Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out id);

    private bool TryGetOrganizationId(out Guid id) => Guid.TryParse(Context.User?.FindFirst("tenant_id")?.Value, out id) && id != Guid.Empty;
}
