using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SignalDesk.Infrastructure.Health;

public sealed class OpenSearchHealthCheck : IHealthCheck
{
    private readonly HttpClient _httpClient;
    private readonly string _url;

    public OpenSearchHealthCheck(
        HttpClient httpClient,
        string url)
    {
        _httpClient = httpClient;
        _url = url;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync(
                $"{_url}/_cluster/health",
                cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                return HealthCheckResult.Healthy(
                    "OpenSearch is reachable.");
            }

            return HealthCheckResult.Unhealthy(
                $"OpenSearch returned HTTP {(int)response.StatusCode}.");
        }
        catch (OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy(
                "OpenSearch health check timed out.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy(
                "OpenSearch is unreachable.",
                ex);
        }
    }
}