using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SignalDesk.Application.Common.Exceptions;

namespace SignalDesk.Api.Middleware;

public class GlobalExceptionHandlerMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionHandlerMiddleware> _logger;

    public GlobalExceptionHandlerMiddleware(RequestDelegate next, ILogger<GlobalExceptionHandlerMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        var traceId = Activity.Current?.Id ?? context.TraceIdentifier;

        ProblemDetails problemDetails;
        int statusCode;

        switch (exception)
        {
            case ValidationException valEx:
                statusCode = StatusCodes.Status400BadRequest;
                problemDetails = new ValidationProblemDetails(valEx.Errors)
                {
                    Type = "https://signaldesk.io/errors/validation-error",
                    Title = "One or more validation errors occurred.",
                    Status = statusCode,
                    Detail = "The request payload failed validation.",
                    Instance = context.Request.Path
                };
                _logger.LogWarning(valEx, "Validation failure on {Path} (TraceId: {TraceId})", context.Request.Path, traceId);
                break;

            case NotFoundException notFoundEx:
                statusCode = StatusCodes.Status404NotFound;
                problemDetails = new ProblemDetails
                {
                    Type = "https://signaldesk.io/errors/not-found",
                    Title = "Resource not found",
                    Status = statusCode,
                    Detail = notFoundEx.Message,
                    Instance = context.Request.Path
                };
                _logger.LogInformation("Resource not found on {Path} (TraceId: {TraceId}): {Message}", context.Request.Path, traceId, notFoundEx.Message);
                break;

            case ConflictException conflictEx:
                statusCode = StatusCodes.Status409Conflict;
                problemDetails = new ProblemDetails
                {
                    Type = "https://signaldesk.io/errors/conflict",
                    Title = "Resource Conflict",
                    Status = statusCode,
                    Detail = conflictEx.Message,
                    Instance = context.Request.Path
                };
                _logger.LogWarning("Conflict on {Path} (TraceId: {TraceId}): {Message}", context.Request.Path, traceId, conflictEx.Message);
                break;

            case DbUpdateConcurrencyException concurrencyEx:
                statusCode = StatusCodes.Status409Conflict;
                problemDetails = new ProblemDetails
                {
                    Type = "https://signaldesk.io/errors/concurrency-conflict",
                    Title = "Resource Conflict",
                    Status = statusCode,
                    Detail = "The resource has been modified by another process. Please reload the latest state before retrying.",
                    Instance = context.Request.Path
                };
                _logger.LogWarning(concurrencyEx, "Optimistic concurrency collision on {Path} (TraceId: {TraceId})", context.Request.Path, traceId);
                break;

            case DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } uniqueViolation:
                statusCode = StatusCodes.Status409Conflict;
                problemDetails = new ProblemDetails
                {
                    Type = "https://signaldesk.io/errors/conflict",
                    Title = "Resource Conflict",
                    Status = statusCode,
                    Detail = "A resource with the same unique value already exists.",
                    Instance = context.Request.Path
                };
                _logger.LogWarning(uniqueViolation, "Unique constraint conflict on {Path} (TraceId: {TraceId})", context.Request.Path, traceId);
                break;

            default:
                statusCode = StatusCodes.Status500InternalServerError;
                problemDetails = new ProblemDetails
                {
                    Type = "https://signaldesk.io/errors/internal-server-error",
                    Title = "An unexpected error occurred while processing your request.",
                    Status = statusCode,
                    Detail = "An internal server error occurred.",
                    Instance = context.Request.Path
                };
                _logger.LogError(exception, "Unhandled exception on {Path} (TraceId: {TraceId})", context.Request.Path, traceId);
                break;
        }

        problemDetails.Extensions["traceId"] = traceId;

        context.Response.ContentType = "application/problem+json";
        context.Response.StatusCode = statusCode;

        var json = JsonSerializer.Serialize(problemDetails, problemDetails.GetType(), new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        });

        await context.Response.WriteAsync(json);
    }
}
