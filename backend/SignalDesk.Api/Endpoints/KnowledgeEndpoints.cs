using MediatR;
using Microsoft.AspNetCore.Mvc;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Knowledge.Commands;
using SignalDesk.Application.Features.Knowledge.DTOs;
using SignalDesk.Application.Features.Knowledge.Queries;

namespace SignalDesk.Api.Endpoints;

public static class KnowledgeEndpoints
{
    public static void MapKnowledgeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/knowledge")
            .WithTags("Knowledge")
            .RequireAuthorization("SupportStaff");

        // GET /api/v1/knowledge
        group.MapGet("/", async (
            [FromQuery] int page,
            [FromQuery] int pageSize,
            [FromQuery] string? status,
            [FromQuery] string? category,
            [FromQuery] string? search,
            IMediator mediator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new GetArticlesQuery(
                    page <= 0 ? 1 : page,
                    pageSize <= 0 ? 20 : pageSize,
                    status,
                    category,
                    search,
                    PublishedOnly: context.User.IsInRole("SupportAgent")),
                ct);
            return Results.Ok(result);
        })
        .WithName("GetArticles")
        .WithSummary("List knowledge articles with pagination and filters")
        .Produces<PagedResult<KnowledgeArticleDto>>();

        group.MapGet("/search", async (
            [FromQuery] string q,
            [FromQuery] int topK,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var results = await mediator.Send(new SearchArticlesQuery(q ?? string.Empty, topK <= 0 ? 3 : topK), ct);
            return Results.Ok(new ApiResponse<IReadOnlyList<KnowledgeArticleDto>> { Data = results });
        })
        .WithName("SearchKnowledgeArticles")
        .WithSummary("Search published knowledge using semantic ranking with keyword fallback")
        .Produces<ApiResponse<IReadOnlyList<KnowledgeArticleDto>>>();

        // GET /api/v1/knowledge/{id}
        group.MapGet("/{id:guid}", async (Guid id, IMediator mediator, HttpContext context, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetArticleByIdQuery(
                id, PublishedOnly: context.User.IsInRole("SupportAgent")), ct);
            return Results.Ok(new ApiResponse<KnowledgeArticleDto> { Data = result });
        })
        .WithName("GetArticleById")
        .WithSummary("Get a knowledge article by ID")
        .Produces<ApiResponse<KnowledgeArticleDto>>()
        .Produces(StatusCodes.Status404NotFound);

        // POST /api/v1/knowledge
        group.MapPost("/", async (
            [FromBody] CreateArticleCommand command,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return Results.Created(
                $"/api/v1/knowledge/{result.Id}",
                new ApiResponse<KnowledgeArticleDto> { Data = result });
        })
        .WithName("CreateArticle")
        .WithSummary("Create a new knowledge article (Draft)")
        .RequireAuthorization("TicketAssignment")
        .Produces<ApiResponse<KnowledgeArticleDto>>(StatusCodes.Status201Created)
        .Produces(StatusCodes.Status400BadRequest);

        // PUT /api/v1/knowledge/{id}
        group.MapPut("/{id:guid}", async (
            Guid id,
            [FromBody] UpdateArticleRequest request,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new UpdateArticleCommand(id, request.Title, request.Category, request.Content), ct);
            return Results.Ok(new ApiResponse<KnowledgeArticleDto> { Data = result });
        })
        .WithName("UpdateArticle")
        .WithSummary("Edit a Draft or Published article (increments version, clears embedding)")
        .RequireAuthorization("TicketAssignment")
        .Produces<ApiResponse<KnowledgeArticleDto>>()
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict);

        // POST /api/v1/knowledge/{id}/publish
        group.MapPost("/{id:guid}/publish", async (
            Guid id,
            IMediator mediator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var userId = Guid.TryParse(
                context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
                out var uid) ? uid : Guid.Empty;

            var result = await mediator.Send(new PublishArticleCommand(id, userId), ct);
            return Results.Ok(new ApiResponse<KnowledgeArticleDto> { Data = result });
        })
        .WithName("PublishArticle")
        .WithSummary("Publish a Draft article — generates embedding and emits KnowledgeArticlePublished event")
        .RequireAuthorization("TicketAssignment")
        .Produces<ApiResponse<KnowledgeArticleDto>>()
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict);

        // POST /api/v1/knowledge/{id}/archive
        group.MapPost("/{id:guid}/archive", async (Guid id, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ArchiveArticleCommand(id), ct);
            return Results.Ok(new ApiResponse<KnowledgeArticleDto> { Data = result });
        })
        .WithName("ArchiveArticle")
        .WithSummary("Archive a knowledge article")
        .RequireAuthorization("TicketAssignment")
        .Produces<ApiResponse<KnowledgeArticleDto>>()
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict);
    }
}

public record UpdateArticleRequest(string Title, string Category, string Content);
