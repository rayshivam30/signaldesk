using MediatR;
using Microsoft.AspNetCore.Mvc;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Teams.Commands;
using SignalDesk.Application.Features.Teams.DTOs;
using SignalDesk.Application.Features.Teams.Queries;

namespace SignalDesk.Api.Endpoints;

public static class TeamEndpoints
{
    public static void MapTeamEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/teams")
            .WithTags("Teams")
            .RequireAuthorization("SupportStaff");

        // GET /api/v1/teams
        group.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetTeamsQuery(), ct);
            return Results.Ok(new ApiResponse<IReadOnlyList<TeamDto>> { Data = result });
        })
        .WithName("GetTeams")
        .WithSummary("List all teams in the organization")
        .Produces<ApiResponse<IReadOnlyList<TeamDto>>>();

        // POST /api/v1/teams
        group.MapPost("/", async ([FromBody] CreateTeamCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return Results.Created($"/api/v1/teams/{result.Id}", new ApiResponse<TeamDto> { Data = result });
        })
        .WithName("CreateTeam")
        .WithSummary("Create a new support team")
        .RequireAuthorization("OrganizationAdmin")
        .Produces<ApiResponse<TeamDto>>(StatusCodes.Status201Created)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status409Conflict);
    }
}
