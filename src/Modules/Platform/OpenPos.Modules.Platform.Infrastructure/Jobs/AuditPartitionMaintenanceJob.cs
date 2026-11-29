// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Jobs;

/// <summary>Keeps the monthly partitions of <c>platform.audit_log</c> created 12 months ahead.</summary>
/// <param name="session">The database session used to call the partition function.</param>
/// <param name="logger">The logger that reports the created partitions.</param>
internal sealed class AuditPartitionMaintenanceJob(IDbSession session, ILogger<AuditPartitionMaintenanceJob> logger) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "platform.audit-partitions";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Cron("30 2 * * *");

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var created = await session.ExecuteScalarAsync<int>("SELECT platform.ensure_audit_partitions(12)", cancellationToken: cancellationToken);
        if (created > 0)
        {
            logger.LogInformation("Created {Count} audit_log partition(s)", created);
        }
    }
}
