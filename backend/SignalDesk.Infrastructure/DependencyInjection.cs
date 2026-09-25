using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SignalDesk.Api.Health;
using SignalDesk.Infrastructure.Health;

namespace SignalDesk.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSignalDeskInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var postgresConnection =
            configuration.GetConnectionString("Postgres");

        var openSearchUrl =
            configuration["OpenSearch:Url"]!;

        services.AddHttpClient(
            "OpenSearch",
            client =>
            {
                client.Timeout = TimeSpan.FromSeconds(5);
            });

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