using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using SignalDesk.Api.Middleware;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Tests;

public class TenantMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_WhenClaimPresent_SetsTenantContext()
    {
        // Arrange
        var expectedTenantId = Guid.NewGuid();
        var tenantContext = new TenantContext();
        var middleware = new TenantMiddleware(_ => Task.CompletedTask);

        var context = new DefaultHttpContext();
        var claims = new[] { new Claim("tenant_id", expectedTenantId.ToString()) };
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        Assert.Equal(expectedTenantId, tenantContext.OrganizationId);
    }

    [Fact]
    public async Task InvokeAsync_WhenHeaderPresent_SetsTenantContext()
    {
        // Arrange
        var expectedTenantId = Guid.NewGuid();
        var tenantContext = new TenantContext();
        var middleware = new TenantMiddleware(_ => Task.CompletedTask);

        var context = new DefaultHttpContext();
        context.Request.Headers["X-Tenant-Id"] = expectedTenantId.ToString();

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        Assert.Equal(expectedTenantId, tenantContext.OrganizationId);
    }

    [Fact]
    public async Task InvokeAsync_WhenNoTenantInfo_LeavesOrganizationIdNull()
    {
        // Arrange
        var tenantContext = new TenantContext();
        var middleware = new TenantMiddleware(_ => Task.CompletedTask);

        var context = new DefaultHttpContext();

        // Act
        await middleware.InvokeAsync(context, tenantContext);

        // Assert
        Assert.Null(tenantContext.OrganizationId);
    }
}
