// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.Logging;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Jobs;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;

namespace OpenPos.Modules.Platform.Infrastructure.Jobs;

/// <summary>Daily walk of the audit hash chain (SEG-01 RN-4). A broken chain is logged at critical level.</summary>
internal sealed class AuditChainVerificationJob(IAuditChainVerifier verifier, ILogger<AuditChainVerificationJob> logger) : IScheduledJob
{
    public string Name => "platform.audit-chain-verification";

    public JobSchedule Schedule => JobSchedule.Cron("0 3 * * *");

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var result = await verifier.VerifyAsync(cancellationToken: cancellationToken);
        if (result.Valid)
        {
            logger.LogInformation("Audit chain verified: {Count} entries are consistent", result.EntriesChecked);
        }
        else
        {
            logger.LogCritical("AUDIT CHAIN BROKEN at entry {EntryId} (seq {Seq}) after {Count} verified entries", result.FirstBrokenId, result.FirstBrokenSeq, result.EntriesChecked);
        }
    }
}

/// <summary>Keeps the monthly partitions of <c>platform.audit_log</c> created 12 months ahead.</summary>
internal sealed class AuditPartitionMaintenanceJob(IDbSession session, ILogger<AuditPartitionMaintenanceJob> logger) : IScheduledJob
{
    public string Name => "platform.audit-partitions";

    public JobSchedule Schedule => JobSchedule.Cron("30 2 * * *");

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var created = await session.ExecuteScalarAsync<int>("SELECT platform.ensure_audit_partitions(12)", cancellationToken: cancellationToken);
        if (created > 0)
        {
            logger.LogInformation("Created {Count} audit_log partition(s)", created);
        }
    }
}
