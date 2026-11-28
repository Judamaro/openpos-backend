// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Api.Health;

/// <summary>Ready when the database answers and every module has applied all its migrations (OSS-01).</summary>
/// <param name="dataSource">The shared PostgreSQL data source.</param>
/// <param name="migrations">Reports whether every module has applied its migrations.</param>
internal sealed class ReadinessHealthCheck(NpgsqlDataSource dataSource, MigrationRunner migrations) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = dataSource.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("database unreachable", ex);
        }

        try
        {
            return await migrations.IsUpToDateAsync(cancellationToken)
                ? HealthCheckResult.Healthy("database reachable, migrations applied")
                : HealthCheckResult.Unhealthy("pending migrations");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("cannot determine migration state", ex);
        }
    }
}
