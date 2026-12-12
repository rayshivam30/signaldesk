using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Formatting.Json;
using SignalDesk.Api.Security;
using SignalDesk.Api.Endpoints;
using SignalDesk.Api.Middleware;
using SignalDesk.Api.Hubs;
using SignalDesk.Api.Observability;
using SignalDesk.Application;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(new JsonFormatter(renderMessage: true))
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    var dataProtectionPath = builder.Configuration["DataProtection:Path"];
    var dataProtection = builder.Services.AddDataProtection();
    if (!string.IsNullOrWhiteSpace(dataProtectionPath))
    {
        Directory.CreateDirectory(dataProtectionPath);
        dataProtection.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath));
    }
    builder.WebHost.ConfigureKestrel(options =>
    {
        options.Limits.MaxRequestBodySize = 11 * 1024 * 1024;
        options.Limits.MaxRequestHeadersTotalSize = 16 * 1024;
    });
    var serviceName = builder.Configuration["OTEL_SERVICE_NAME"] ?? "signaldesk-api";
    var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];

    // Configure Serilog
    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("ServiceName", serviceName)
        .WriteTo.Console(new JsonFormatter(renderMessage: true)));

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
    if (builder.Configuration.GetValue("BackgroundWorkers:Enabled", true))
        builder.Services.AddHostedService<DependencyHealthMetricsService>();

    builder.Services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService(serviceName, serviceVersion: "1.0.0"))
        .WithTracing(tracing =>
        {
            tracing.AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddSource(SignalDesk.Infrastructure.Observability.SignalDeskTelemetry.InstrumentationName);
            if (Uri.TryCreate(otlpEndpoint, UriKind.Absolute, out var traceEndpoint))
                tracing.AddOtlpExporter(options => options.Endpoint = traceEndpoint);
        })
        .WithMetrics(metrics =>
        {
            metrics.AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(SignalDesk.Infrastructure.Observability.SignalDeskTelemetry.InstrumentationName);
            if (Uri.TryCreate(otlpEndpoint, UriKind.Absolute, out var metricsEndpoint))
                metrics.AddOtlpExporter(options => options.Endpoint = metricsEndpoint);
        });
    builder.Services.AddSignalR();
    builder.Services.AddSingleton<AgentPresenceTracker>();
    builder.Services.AddSingleton<ITicketRealtimePublisher, SignalRTicketRealtimePublisher>();

    var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    builder.Services.AddCors(options => options.AddPolicy("frontend", policy =>
    {
        if (allowedOrigins.Length > 0)
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()
                .WithExposedHeaders(CorrelationIdMiddleware.HeaderName);
    }));

    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
        options.AddPolicy("registration", context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromHours(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
        options.AddPolicy("email-inbound", context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    });

    var jwt = builder.Configuration.GetSection("Authentication:Jwt");
    var jwtIssuer = jwt["Issuer"] ?? throw new InvalidOperationException("JWT issuer is not configured.");
    var jwtAudience = jwt["Audience"] ?? throw new InvalidOperationException("JWT audience is not configured.");
    var jwtSigningKey = jwt["SigningKey"];
    if (string.IsNullOrWhiteSpace(jwtSigningKey) || Encoding.UTF8.GetByteCount(jwtSigningKey) < 32)
        throw new InvalidOperationException("JWT signing key must be configured with at least 32 bytes.");

    var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKey));
    builder.Services.AddSingleton(new SignalDesk.Application.Features.Tickets.Commands.ReopenPolicy(builder.Configuration.GetValue("AutoClose:IdleHours", 48)));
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
                    var cookieToken = context.Request.Cookies["sd_access"];
                    if (!string.IsNullOrWhiteSpace(cookieToken))
                        context.Token = cookieToken;
                    var token = context.Request.Query["access_token"];
                    if (string.IsNullOrEmpty(context.Token) && !string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs/tickets"))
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
        options.AddPolicy("CustomerPortal", policy => policy.RequireRole(UserRole.Customer.ToString()));
    });

    var app = builder.Build();

    // Seed demo data in Development when SIGNALDESK_SEED_DEMO=true
    if (app.Environment.IsDevelopment()
        || string.Equals(app.Configuration["SIGNALDESK_SEED_DEMO"], "true", StringComparison.OrdinalIgnoreCase))
    {
        using var scope = app.Services.CreateScope();
        var db            = scope.ServiceProvider.GetRequiredService<SignalDesk.Infrastructure.Persistence.ApplicationDbContext>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<SignalDesk.Application.Common.Interfaces.ITenantContext>();
        var seedLogger    = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DemoDataSeeder");
        await SignalDesk.Infrastructure.Persistence.DemoDataSeeder.SeedAsync(db, tenantContext, seedLogger);
    }

    // Global RFC 7807 Error Handling
    app.UseMiddleware<GlobalExceptionHandlerMiddleware>();

    // Nginx normalizes the ACA-provided rightmost client address and overwrites
    // this header; the API is reachable only through internal ACA ingress.
    app.UseMiddleware<ClientAddressMiddleware>();

    // Correlation is established before request logging and response handling.
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseMiddleware<SecurityHeadersMiddleware>();

    // Serilog Request Logging
    app.UseSerilogRequestLogging();

    app.UseRouting();
    app.UseCors("frontend");
    app.UseRateLimiter();
    app.UseAuthentication();

    // Tenant Resolution
    app.UseMiddleware<TenantMiddleware>();

    app.UseAuthorization();
    app.Use(async (context, next) =>
    {
        if (context.User.Identity?.IsAuthenticated == true &&
            context.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>() != null &&
            context.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() == null)
        {
            var db = context.RequestServices.GetRequiredService<IApplicationDbContext>();
            if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
                || !Enum.TryParse<UserRole>(context.User.FindFirstValue(ClaimTypes.Role), out var role)
                || !await db.Users.AnyAsync(u => u.Id == id && u.Status == "Active" && u.Role == role, context.RequestAborted))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
        }
        await next();
    });

    // OpenAPI (dev only)
    if (app.Environment.IsDevelopment())
        app.MapOpenApi().AllowAnonymous();

    // Root info endpoint
    app.MapGet("/", () => Results.Ok(new { name = "SignalDesk API", version = "1.0" }))
        .AllowAnonymous();

    // Domain endpoints
    app.MapIdentityEndpoints();
    app.MapWorkspaceEndpoints();
    app.MapInboundEmailEndpoints();
    app.MapCustomerPortalEndpoints();
    app.MapTicketEndpoints();
    app.MapCustomerEndpoints();
    app.MapTeamEndpoints();
    app.MapKnowledgeEndpoints();
    app.MapSlaEndpoints();
    app.MapNotificationEndpoints();
    app.MapAnalyticsEndpoints();
    app.MapOutboxAdminEndpoints();
    app.MapTicketAttachmentEndpoints();
    app.MapOrganizationSettingsEndpoints();
    app.MapHub<TicketUpdatesHub>("/hubs/tickets");

    // Health Check endpoint
    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        Predicate = _ => true,
        ResultStatusCodes =
        {
            [Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Healthy] = StatusCodes.Status200OK,
            [Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded] = StatusCodes.Status207MultiStatus,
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

    // A summary-only endpoint is safe to expose through the public frontend
    // proxy and avoids disclosing dependency names and timing details.
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = _ => true,
        ResultStatusCodes =
        {
            [Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Healthy] = StatusCodes.Status200OK,
            [Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded] = StatusCodes.Status207MultiStatus,
            [Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
        },
        ResponseWriter = (context, report) =>
        {
            context.Response.ContentType = "application/json";
            return context.Response.WriteAsJsonAsync(new { status = report.Status.ToString() });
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
