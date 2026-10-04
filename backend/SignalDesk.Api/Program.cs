using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using SignalDesk.Api.Security;
using SignalDesk.Api.Endpoints;
using SignalDesk.Api.Middleware;
using SignalDesk.Api.Hubs;
using SignalDesk.Application;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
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
    builder.Services.AddSignalR();
    builder.Services.AddSingleton<ITicketRealtimePublisher, SignalRTicketRealtimePublisher>();

    var jwt = builder.Configuration.GetSection("Authentication:Jwt");
    var jwtIssuer = jwt["Issuer"] ?? throw new InvalidOperationException("JWT issuer is not configured.");
    var jwtAudience = jwt["Audience"] ?? throw new InvalidOperationException("JWT audience is not configured.");
    var jwtSigningKey = jwt["SigningKey"];
    if (string.IsNullOrWhiteSpace(jwtSigningKey) || Encoding.UTF8.GetByteCount(jwtSigningKey) < 32)
        throw new InvalidOperationException("JWT signing key must be configured with at least 32 bytes.");

    var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKey));
    builder.Services.AddSingleton<IAccessTokenService, JwtTokenService>();
    builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.MapInboundClaims = true;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,
                ValidateAudience = true,
                ValidAudience = jwtAudience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = signingKey,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = ClaimTypes.Name,
                RoleClaimType = ClaimTypes.Role
            };
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var token = context.Request.Query["access_token"];
                    if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs/tickets"))
                        context.Token = token;
                    return Task.CompletedTask;
                }
            };
    });
    builder.Services.AddAuthorization(options =>
    {
        options.FallbackPolicy = options.DefaultPolicy;
        options.AddPolicy("SupportStaff", policy => policy.RequireRole(
            UserRole.OrganizationAdmin.ToString(),
            UserRole.SupportManager.ToString(),
            UserRole.SupportAgent.ToString()));
        options.AddPolicy("OrganizationAdmin", policy => policy.RequireRole(
            UserRole.OrganizationAdmin.ToString()));
        options.AddPolicy("TicketAssignment", policy => policy.RequireRole(
            UserRole.OrganizationAdmin.ToString(),
            UserRole.SupportManager.ToString()));
    });

    var app = builder.Build();

    // Global RFC 7807 Error Handling
    app.UseMiddleware<GlobalExceptionHandlerMiddleware>();

    // Serilog Request Logging
    app.UseSerilogRequestLogging();

    app.UseAuthentication();

    // Tenant Resolution
    app.UseMiddleware<TenantMiddleware>();

    app.UseAuthorization();

    // OpenAPI (dev only)
    if (app.Environment.IsDevelopment())
        app.MapOpenApi().AllowAnonymous();

    // Root info endpoint
    app.MapGet("/", () => Results.Ok(new { name = "SignalDesk API", version = "1.0" }))
        .AllowAnonymous();

    // Domain endpoints
    app.MapIdentityEndpoints();
    app.MapTicketEndpoints();
    app.MapCustomerEndpoints();
    app.MapTeamEndpoints();
    app.MapKnowledgeEndpoints();
    app.MapSlaEndpoints();
    app.MapNotificationEndpoints();
    app.MapHub<TicketUpdatesHub>("/hubs/tickets");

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
    }).AllowAnonymous();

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
