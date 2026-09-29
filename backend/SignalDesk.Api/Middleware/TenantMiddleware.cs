using System.Security.Claims;
using SignalDesk.Application.Common.Interfaces;

namespace SignalDesk.Api.Middleware;

public class TenantMiddleware
{
    private readonly RequestDelegate _next;

    public TenantMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext)
    {
        // 1. Resolve from JWT Claims if authenticated
        var tenantClaim = context.User.FindFirst("tenant_id")?.Value
            ?? context.User.FindFirst("organization_id")?.Value;

        if (Guid.TryParse(tenantClaim, out var tenantId))
        {
            tenantContext.SetTenant(tenantId);
        }
        // 2. Allow X-Tenant-Id header during development / unauthenticated testing
        else if (context.Request.Headers.TryGetValue("X-Tenant-Id", out var headerVal) &&
                 Guid.TryParse(headerVal.FirstOrDefault(), out var headerTenantId))
        {
            tenantContext.SetTenant(headerTenantId);
        }

        await _next(context);
    }
}
