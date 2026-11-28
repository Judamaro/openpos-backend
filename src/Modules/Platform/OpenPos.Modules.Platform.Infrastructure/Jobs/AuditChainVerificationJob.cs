// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Jobs;

/// <summary>Daily walk of the audit hash chain (SEG-01 RN-4). A broken chain is logged at critical level.</summary>
/// <param name="verifier">The verifier that walks the chain.</param>
/// <param name="logger">The logger that reports the outcome.</param>
internal sealed class AuditChainVerificationJob(IAuditChainVerifier verifier, ILogger<AuditChainVerificationJob> logger) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "platform.audit-chain-verification";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Cron("0 3 * * *");

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        AuditChainVerification result = await verifier.VerifyAsync(cancellationToken: cancellationToken);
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
