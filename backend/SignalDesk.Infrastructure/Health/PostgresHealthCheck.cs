using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace SignalDesk.Infrastructure.Health;

public sealed class PostgresHealthCheck : IHealthCheck
{
    private readonly string _connectionString;

    public PostgresHealthCheck(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new NpgsqlConnection(_connectionString);

            await connection.OpenAsync(cancellationToken);

            await using var command = new NpgsqlCommand(
                "SELECT 1;",
                connection);

            await command.ExecuteScalarAsync(cancellationToken);

            return HealthCheckResult.Healthy(
                "PostgreSQL is reachable.");
        }
        catch (OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy(
                "PostgreSQL health check timed out.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy(
                "PostgreSQL is unreachable.",
                ex);
        }
    }
}