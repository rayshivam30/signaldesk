using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;

namespace SignalDesk.Api.Endpoints;

public static class OrganizationSettingsEndpoints
{
    public static void MapOrganizationSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/organization/settings")
            .WithTags("Organization")
            .RequireAuthorization("SupportStaff");

        // GET /api/v1/organization/settings
        group.MapGet("/", async (
            IApplicationDbContext db,
            ITenantContext tenant,
            CancellationToken ct) =>
        {
            if (!tenant.OrganizationId.HasValue) return Results.Unauthorized();
            var org = await db.Organizations
                .AsNoTracking()
                .SingleOrDefaultAsync(o => o.Id == tenant.OrganizationId.Value, ct);
            if (org is null) return Results.NotFound();
            return Results.Ok(new OrgSettingsDto(org.Name, org.Timezone));
        })
        .WithSummary("Get organization display settings")
        .Produces<OrgSettingsDto>();

        // PATCH /api/v1/organization/settings
        group.MapPatch("/", async (
            [FromBody] UpdateOrgSettingsRequest request,
            IApplicationDbContext db,
            ITenantContext tenant,
            CancellationToken ct) =>
        {
            if (!tenant.OrganizationId.HasValue) return Results.Unauthorized();
            var org = await db.Organizations
                .SingleOrDefaultAsync(o => o.Id == tenant.OrganizationId.Value, ct);
            if (org is null) return Results.NotFound();

            if (!string.IsNullOrWhiteSpace(request.Timezone))
            {
                // Validate IANA timezone identifier
                try { TimeZoneInfo.FindSystemTimeZoneById(request.Timezone); }
                catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
                {
                    return Results.Problem(
                        detail: $"'{request.Timezone}' is not a recognised IANA timezone identifier.",
                        statusCode: StatusCodes.Status422UnprocessableEntity);
                }
                org.Timezone = request.Timezone.Trim();
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(new OrgSettingsDto(org.Name, org.Timezone));
        })
        .WithSummary("Update organization display settings (admin/manager only)")
        .RequireAuthorization("TicketAssignment")
        .Produces<OrgSettingsDto>()
        .Produces(StatusCodes.Status422UnprocessableEntity);
    }
}

public sealed record OrgSettingsDto(string Name, string Timezone);
public sealed record UpdateOrgSettingsRequest(string? Timezone);
