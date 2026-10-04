using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Api.Endpoints;

public static class SlaEndpoints
{
    public static void MapSlaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/organization/sla-policies")
            .WithTags("SLA Policies");

        group.MapGet("/", async (ISlaPolicyService service, CancellationToken cancellationToken) =>
                Results.Ok(new ApiResponse<IReadOnlyList<SlaPolicyDto>>
                    { Data = await service.GetPoliciesAsync(cancellationToken) }))
            .RequireAuthorization("TicketAssignment")
            .WithSummary("List this organization's SLA policy matrix");

        group.MapPut("/{customerTier}/{priority}", async (
                string customerTier, string priority, UpdateSlaPolicyRequest request,
                ISlaPolicyService service, CancellationToken cancellationToken) =>
            {
                if (customerTier is not ("Standard" or "Premium" or "Enterprise") ||
                    !Enum.TryParse<TicketPriority>(priority, true, out var parsedPriority) ||
                    request.FirstResponseMinutes is < 1 or > 43200 ||
                    request.ResolutionMinutes is < 1 or > 129600)
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["policy"] = ["Choose a supported tier and priority and enter valid positive SLA durations."]
                    });

                var policy = new SlaPolicyDto(customerTier, parsedPriority,
                    request.FirstResponseMinutes, request.ResolutionMinutes);
                await service.SavePolicyAsync(policy, cancellationToken);
                return Results.Ok(new ApiResponse<SlaPolicyDto> { Data = policy });
            })
            .RequireAuthorization("OrganizationAdmin")
            .WithSummary("Create or update an organization SLA target");
    }
}

public sealed record UpdateSlaPolicyRequest(int FirstResponseMinutes, int ResolutionMinutes);
