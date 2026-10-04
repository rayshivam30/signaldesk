using Microsoft.Extensions.Diagnostics.HealthChecks;
using SignalDesk.Infrastructure.Observability;

namespace SignalDesk.Api.Observability;

public sealed class DependencyHealthMetricsService(
    HealthCheckService healthChecks,
    ILogger<DependencyHealthMetricsService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var report = await healthChecks.CheckHealthAsync(stoppingToken);
                foreach (var (name, entry) in report.Entries)
                {
                    SignalDeskTelemetry.RecordDependencyHealth(
                        name,
                        entry.Status == HealthStatus.Healthy,
                        entry.Duration.TotalMilliseconds);
                    if (entry.Status != HealthStatus.Healthy)
                        logger.LogWarning("Dependency health check {Dependency} is {Status}: {Description}",
                            name, entry.Status, entry.Description);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Dependency health metric collection failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
