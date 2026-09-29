using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Serilog;
using SignalDesk.Api.Endpoints;
using SignalDesk.Api.Middleware;
using SignalDesk.Application;
using SignalDesk.Infrastructure;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Configure Serilog
    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] [{TraceId}] {Message:lj}{NewLine}{Exception}"));

    // JSON serialization: enums as strings
    builder.Services.ConfigureHttpJsonOptions(options =>
    {
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });

    // OpenAPI
    builder.Services.AddOpenApi();

    // Add Application & Infrastructure layers
    builder.Services.AddSignalDeskApplication();
    builder.Services.AddSignalDeskInfrastructure(builder.Configuration);

    var app = builder.Build();

    // Global RFC 7807 Error Handling
    app.UseMiddleware<GlobalExceptionHandlerMiddleware>();

    // Serilog Request Logging
    app.UseSerilogRequestLogging();

    // Tenant Resolution
    app.UseMiddleware<TenantMiddleware>();

    // OpenAPI (dev only)
    if (app.Environment.IsDevelopment())
        app.MapOpenApi();

    // Root info endpoint
    app.MapGet("/", () => Results.Ok(new { name = "SignalDesk API", version = "1.0" }));

    // Domain endpoints
    app.MapTicketEndpoints();

    // Health Check endpoint
    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        Predicate = _ => true,
        ResultStatusCodes =
        {
            [Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Healthy] = StatusCodes.Status200OK,
            [Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
            [Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
        },
        ResponseWriter = async (context, report) =>
        {
            context.Response.ContentType = "application/json";

            var response = new
            {
                status = report.Status.ToString(),
                totalDurationMs = report.TotalDuration.TotalMilliseconds,
                checks = report.Entries.Select(entry => new
                {
                    name = entry.Key,
                    status = entry.Value.Status.ToString(),
                    durationMs = entry.Value.Duration.TotalMilliseconds,
                    description = entry.Value.Description
                })
            };

            await context.Response.WriteAsync(
                JsonSerializer.Serialize(response, new JsonSerializerOptions { WriteIndented = true }));
        }
    });

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "SignalDesk Application terminated unexpectedly during startup.");
}
finally
{
    Log.CloseAndFlush();
}
