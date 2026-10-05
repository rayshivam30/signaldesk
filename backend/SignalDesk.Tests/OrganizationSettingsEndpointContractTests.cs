using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Api.Endpoints;

namespace SignalDesk.Tests;

public sealed class OrganizationSettingsEndpointContractTests
{
    [Fact]
    public void OrganizationSettingsRoutes_RequireSupportStaffAndNeverAllowAnonymous()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddTransient<IApplicationDbContext>(_ => throw new NotSupportedException());
        builder.Services.AddTransient<ITenantContext>(_ => throw new NotSupportedException());
        using var app = builder.Build();
        app.MapOrganizationSettingsEndpoints();

        var routes = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText == "/api/v1/organization/settings/")
            .ToArray();

        Assert.Equal(2, routes.Length);
        foreach (var route in routes)
        {
            Assert.Null(route.Metadata.GetMetadata<IAllowAnonymous>());
            Assert.Contains(route.Metadata.GetOrderedMetadata<IAuthorizeData>(),
                metadata => metadata.Policy == "SupportStaff");
        }
    }
}
