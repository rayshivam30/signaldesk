using System.Text.Json;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using SignalDesk.Api.Middleware;
using SignalDesk.Application.Common.Exceptions;

namespace SignalDesk.Tests;

public class GlobalExceptionHandlerTests
{
    private readonly NullLogger<GlobalExceptionHandlerMiddleware> _logger = NullLogger<GlobalExceptionHandlerMiddleware>.Instance;

    [Fact]
    public async Task InvokeAsync_WhenValidationExceptionThrown_Returns400WithProblemDetails()
    {
        // Arrange
        var failures = new List<ValidationFailure>
        {
            new("Subject", "Subject is required."),
            new("Priority", "Invalid priority value.")
        };
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw new ValidationException(failures),
            _logger);

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var json = await reader.ReadToEndAsync();
        var problem = JsonSerializer.Deserialize<ValidationProblemDetails>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(problem);
        Assert.Equal(400, problem.Status);
        Assert.Contains(problem.Errors.Keys, k => string.Equals(k, "Subject", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(problem.Errors.Keys, k => string.Equals(k, "Priority", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task InvokeAsync_WhenNotFoundExceptionThrown_Returns404WithProblemDetails()
    {
        // Arrange
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw new NotFoundException("Ticket", Guid.NewGuid()),
            _logger);

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var json = await reader.ReadToEndAsync();
        var problem = JsonSerializer.Deserialize<ProblemDetails>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(problem);
        Assert.Equal(404, problem.Status);
        Assert.Contains("Ticket", problem.Detail);
    }

    [Fact]
    public async Task InvokeAsync_WhenConflictExceptionThrown_Returns409WithProblemDetails()
    {
        // Arrange
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw new ConflictException("Ticket state conflict."),
            _logger);

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var json = await reader.ReadToEndAsync();
        var problem = JsonSerializer.Deserialize<ProblemDetails>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(problem);
        Assert.Equal(409, problem.Status);
        Assert.Equal("Ticket state conflict.", problem.Detail);
    }

    [Fact]
    public async Task InvokeAsync_WhenUnhandledExceptionThrown_Returns500WithTraceId()
    {
        // Arrange
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw new InvalidOperationException("Something unexpected broke."),
            _logger);

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        // Act
        await middleware.InvokeAsync(context);

        // Assert
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var json = await reader.ReadToEndAsync();
        var problem = JsonSerializer.Deserialize<JsonElement>(json);

        Assert.Equal(500, problem.GetProperty("status").GetInt32());
        Assert.True(problem.TryGetProperty("traceId", out var traceIdProp));
        Assert.False(string.IsNullOrWhiteSpace(traceIdProp.GetString()));
    }
}
