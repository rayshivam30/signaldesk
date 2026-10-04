using MediatR;
using Microsoft.AspNetCore.Mvc;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Customers.Commands;
using SignalDesk.Application.Features.Customers.DTOs;
using SignalDesk.Application.Features.Customers.Queries;

namespace SignalDesk.Api.Endpoints;

public static class CustomerEndpoints
{
    public static void MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/customers")
            .WithTags("Customers")
            .RequireAuthorization("SupportStaff");

        // GET /api/v1/customers
        group.MapGet("/", async (
            [FromQuery] int page,
            [FromQuery] int pageSize,
            [FromQuery] string? email,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new GetCustomersQuery(
                    page <= 0 ? 1 : page,
                    pageSize <= 0 ? 20 : pageSize,
                    email),
                ct);
            return Results.Ok(result);
        })
        .WithName("GetCustomers")
        .WithSummary("List customers with optional email search")
        .Produces<PagedResult<CustomerDto>>();

        // POST /api/v1/customers
        group.MapPost("/", async ([FromBody] CreateCustomerCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return Results.Created($"/api/v1/customers/{result.Id}", new ApiResponse<CustomerDto> { Data = result });
        })
        .WithName("CreateCustomer")
        .WithSummary("Create a new customer record")
        .RequireAuthorization("TicketAssignment")
        .Produces<ApiResponse<CustomerDto>>(StatusCodes.Status201Created)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status409Conflict);
    }
}
