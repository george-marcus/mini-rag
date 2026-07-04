using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace MiniRag.Api.Hosting.HealthChecks;

public sealed class PostgresHealthCheck : IHealthCheck
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly ILogger<PostgresHealthCheck> _logger;

    public PostgresHealthCheck(NpgsqlDataSource dataSource, ILogger<PostgresHealthCheck> logger)
    {
        _dataSource = dataSource;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = _dataSource.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "PostgreSQL health check failed.");
            return HealthCheckResult.Unhealthy("PostgreSQL is unreachable.");
        }
    }
}
