using System.Net;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SignalDesk.Infrastructure.Health;

namespace SignalDesk.Tests;

public sealed class DependencyFailureHealthCheckTests
{
    [Fact]
    public async Task PostgresUnavailable_IsReportedUnhealthyWithoutThrowing()
    {
        var check = new PostgresHealthCheck(
            "Host=127.0.0.1;Port=1;Database=signaldesk;Username=test;Password=test;Timeout=1;Command Timeout=1");

        var result = await check.CheckHealthAsync(CreateContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("PostgreSQL is unreachable.", result.Description);
    }

    [Fact]
    public async Task RedisUnavailable_IsReportedUnhealthy()
    {
        var check = new HealthChecks.Redis.RedisHealthCheck(
            "127.0.0.1:1,abortConnect=true,connectTimeout=250,connectRetry=0");

        var result = await check.CheckHealthAsync(CreateContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    [Fact]
    public async Task OpenSearchServerError_IsReportedUnhealthy()
    {
        using var client = new HttpClient(new StubHandler(() =>
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var check = new OpenSearchHealthCheck(client, "http://opensearch.test");

        var result = await check.CheckHealthAsync(CreateContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("OpenSearch returned HTTP 503.", result.Description);
    }

    [Fact]
    public async Task OpenSearchConnectionFailure_IsReportedUnhealthy()
    {
        using var client = new HttpClient(new StubHandler(() =>
            throw new HttpRequestException("Simulated OpenSearch outage")));
        var check = new OpenSearchHealthCheck(client, "http://opensearch.test");

        var result = await check.CheckHealthAsync(CreateContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("OpenSearch is unreachable.", result.Description);
    }

    private static HealthCheckContext CreateContext() => new()
    {
        Registration = new HealthCheckRegistration(
            "failure-drill",
            _ => throw new NotSupportedException(),
            HealthStatus.Unhealthy,
            [])
    };

    private sealed class StubHandler(
        Func<HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(responseFactory());
    }
}
