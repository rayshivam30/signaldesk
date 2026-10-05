using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Infrastructure.AI;
using SignalDesk.Infrastructure.Health;
using SignalDesk.Infrastructure.Messaging;
using SignalDesk.Infrastructure.Persistence;
using SignalDesk.Infrastructure.Search;
using SignalDesk.Infrastructure.Sla;
using SignalDesk.Infrastructure.Email;

namespace SignalDesk.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSignalDeskInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var backgroundWorkersEnabled = configuration.GetValue("BackgroundWorkers:Enabled", true);
        var postgresConnection =
            configuration.GetConnectionString("Postgres");

        var openSearchUrl =
            configuration["OpenSearch:Url"]!;

        // Tenant Context
        services.AddScoped<ITenantContext, TenantContext>();

        // EF Core PostgreSQL DbContext
        services.AddDbContext<ApplicationDbContext>((sp, options) =>
        {
            options.UseNpgsql(postgresConnection, npgsqlOptions =>
            {
                npgsqlOptions.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
            });
        });

        services.AddScoped<IApplicationDbContext>(sp =>
            sp.GetRequiredService<ApplicationDbContext>());

        services.Configure<SmtpEmailOptions>(configuration.GetSection(SmtpEmailOptions.SectionName));
        services.AddTransient<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<ILoginLockoutService>(serviceProvider => new SignalDesk.Infrastructure.Security.RedisLoginLockoutService(
            configuration,
            serviceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SignalDesk.Infrastructure.Security.RedisLoginLockoutService>>(),
            requireRedis: !string.Equals(
                serviceProvider.GetRequiredService<Microsoft.Extensions.Hosting.IHostEnvironment>().EnvironmentName,
                "Development", StringComparison.OrdinalIgnoreCase)));

        // Outbox service (used by command handlers to enqueue domain events)
        services.AddScoped<IOutboxService, OutboxService>();

        // RabbitMQ message broker
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.AddSingleton<IMessageBroker, RabbitMqMessageBroker>();

        // Register workers only in the dedicated worker deployment. Local
        // development and Compose keep the default enabled behavior.
        services.Configure<OutboxPublisherOptions>(
            configuration.GetSection(OutboxPublisherOptions.SectionName));
        if (backgroundWorkersEnabled)
        {
            services.AddHostedService<OutboxPublisherService>();
            services.AddHostedService<SignalDesk.Infrastructure.Email.OutboxEmailWorker>();
        }

        // AI Analysis Service (OpenAI-compatible provider)
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.SectionName));
        services.AddHttpClient<IAiAnalysisService, OpenAiAnalysisService>(client =>
        {
            var timeout = configuration.GetValue<int?>($"{AiOptions.SectionName}:TimeoutSeconds") ?? 30;
            client.Timeout = TimeSpan.FromSeconds(timeout);
        });

        if (backgroundWorkersEnabled)
        {
            // AI Triage Worker (subscribes to TicketCreated from RabbitMQ)
            services.AddHostedService<AiTriageWorker>();
            services.AddHostedService<KnowledgeIndexingWorker>();
        }

        // Embedding Service (OpenAI text-embedding-3-small)
        services.AddHttpClient<IEmbeddingService, OpenAiEmbeddingService>(client =>
        {
            var timeout = configuration.GetValue<int?>($"{AiOptions.SectionName}:TimeoutSeconds") ?? 30;
            client.Timeout = TimeSpan.FromSeconds(timeout);
        });

        // Health Checks & Infrastructure Clients
        services.AddHttpClient(
            "OpenSearch",
            client =>
            {
                client.BaseAddress = new Uri(openSearchUrl);
                client.Timeout = TimeSpan.FromSeconds(5);
            });

        services.AddScoped<ITicketSearchService, OpenSearchTicketSearchService>();
        if (backgroundWorkersEnabled)
            services.AddHostedService<OpenSearchTicketIndexWorker>();

        services.Configure<SlaPolicyOptions>(configuration.GetSection(SlaPolicyOptions.SectionName));
        services.AddScoped<ISlaPolicyService, ConfiguredSlaPolicyService>();
        services.Configure<SlaMonitorOptions>(configuration.GetSection(SlaMonitorOptions.SectionName));
        services.Configure<AutoCloseOptions>(configuration.GetSection(AutoCloseOptions.SectionName));
        if (backgroundWorkersEnabled)
            services.AddHostedService<AutoCloseWorker>();
        services.AddScoped<INotificationDispatcher, OutboxNotificationDispatcher>();
        if (backgroundWorkersEnabled)
            services.AddHostedService<SlaMonitorWorker>();

        services.AddSingleton(sp =>
        {
            var httpClientFactory =
                sp.GetRequiredService<IHttpClientFactory>();

            var httpClient =
                httpClientFactory.CreateClient("OpenSearch");

            return new OpenSearchHealthCheck(
                httpClient,
                openSearchUrl);
        });

        services
            .AddHealthChecks()
            .AddCheck(
                "postgresql",
                new PostgresHealthCheck(postgresConnection!))
            .AddRedis(
                configuration.GetConnectionString("Redis")!,
                name: "redis")
            .AddRabbitMQ(
                sp =>
                {
                    var factory =
                        new RabbitMQ.Client.ConnectionFactory
                        {
                            HostName = configuration["RabbitMQ:Host"]!,
                            Port = configuration.GetValue<int>(
                                "RabbitMQ:Port"),
                            UserName = configuration["RabbitMQ:Username"]!,
                            Password = configuration["RabbitMQ:Password"]!
                        };

                    return factory.CreateConnectionAsync();
                },
                name: "rabbitmq")
            .AddCheck<OpenSearchHealthCheck>("opensearch");

        return services;
    }
}
