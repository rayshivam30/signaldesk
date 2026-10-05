using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using MediatR;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Api.Security;
using SignalDesk.Domain.Entities;
using SignalDesk.Api.Endpoints;

namespace SignalDesk.Tests;

public sealed class IdentityEndpointContractTests
{
    [Fact]
    public void IdentityRoutes_ExposeExpectedMethodsAndAuthorizationPolicies()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddTransient<IApplicationDbContext>(_ => throw new NotSupportedException());
        builder.Services.AddTransient<ITenantContext>(_ => throw new NotSupportedException());
        builder.Services.AddTransient<IPasswordHasher<User>>(_ => throw new NotSupportedException());
        builder.Services.AddTransient<IAccessTokenService>(_ => throw new NotSupportedException());
        builder.Services.AddTransient<ILoginLockoutService>(_ => throw new NotSupportedException());
        builder.Services.AddTransient<IMediator>(_ => throw new NotSupportedException());
        using var app = builder.Build();
        app.MapIdentityEndpoints();

        var routes = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .ToArray();

        AssertRoute(routes, "/api/v1/auth/register-organization", "POST", allowAnonymous: true, rateLimitPolicy: "registration");
        AssertRoute(routes, "/api/v1/auth/login", "POST", allowAnonymous: true, rateLimitPolicy: "login");
        AssertRoute(routes, "/api/v1/auth/refresh", "POST", allowAnonymous: true, rateLimitPolicy: "login");
        AssertRoute(routes, "/api/v1/auth/logout", "POST", allowAnonymous: true);
        AssertRoute(routes, "/api/v1/auth/logout-all", "POST", allowAnonymous: false);
        AssertRoute(routes, "/api/v1/auth/me", "GET", allowAnonymous: false);
        AssertRoute(routes, "/api/v1/organization/users/", "GET", policy: "TicketAssignment");
        AssertRoute(routes, "/api/v1/organization/users/", "POST", policy: "OrganizationAdmin");
    }

    private static void AssertRoute(
        IReadOnlyCollection<RouteEndpoint> routes,
        string path,
        string method,
        bool? allowAnonymous = null,
        string? policy = null,
        string? rateLimitPolicy = null)
    {
        var endpoint = routes.FirstOrDefault(candidate =>
            string.Equals(candidate.RoutePattern.RawText, path, StringComparison.OrdinalIgnoreCase) &&
            candidate.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));
        Assert.NotNull(endpoint);

        var authorize = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
        if (allowAnonymous.HasValue)
        {
            Assert.Equal(allowAnonymous.Value,
                endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null);
        }
        if (policy is not null)
            Assert.Contains(authorize, metadata => metadata.Policy == policy);
        if (rateLimitPolicy is not null)
            Assert.Equal(rateLimitPolicy, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
    }
}
