using System.Net;

namespace SignalDesk.Api.Middleware;

/// <summary>
/// Reads the client address normalized by the public Nginx proxy. The API
/// Container App has internal ingress and Nginx replaces this header, so
/// caller-supplied X-Forwarded-For values never reach rate limiting directly.
/// </summary>
public sealed class ClientAddressMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (IPAddress.TryParse(context.Request.Headers["X-SignalDesk-Client-IP"], out var address))
            context.Connection.RemoteIpAddress = address;

        var forwardedProto = context.Request.Headers["X-Forwarded-Proto"].ToString();
        if (forwardedProto is "http" or "https")
            context.Request.Scheme = forwardedProto;

        await next(context);
    }
}
