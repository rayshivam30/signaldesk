using System.Net;
using Microsoft.AspNetCore.Http;
using SignalDesk.Api.Middleware;

namespace SignalDesk.Tests;

public sealed class ClientAddressMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_UsesNormalizedProxyAddressBeforeRateLimiting()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.Request.Headers["X-SignalDesk-Client-IP"] = "203.0.113.42";
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        var middleware = new ClientAddressMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        Assert.Equal(IPAddress.Parse("203.0.113.42"), context.Connection.RemoteIpAddress);
        Assert.Equal("https", context.Request.Scheme);
    }

    [Fact]
    public async Task InvokeAsync_IgnoresInvalidClientAddressAndUnsupportedScheme()
    {
        var originalAddress = IPAddress.Loopback;
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = originalAddress;
        context.Request.Scheme = "http";
        context.Request.Headers["X-SignalDesk-Client-IP"] = "attacker-controlled";
        context.Request.Headers["X-Forwarded-Proto"] = "javascript";
        var middleware = new ClientAddressMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        Assert.Equal(originalAddress, context.Connection.RemoteIpAddress);
        Assert.Equal("http", context.Request.Scheme);
    }
}
