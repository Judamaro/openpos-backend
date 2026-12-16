// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Jobs;

/// <summary>
/// Continuous repair of <c>sales.sales.sync_applied</c>, every 10 minutes: tells Sales which sales a terminal pushed, from the operation log
/// (<c>sale.completed_offline</c>, APPLIED or CONFLICT, with a document). It does not depend on time: it reads the operations with
/// <c>sale_flagged = false</c> (the ones this server did not flag when it wrote the sale, which are all of them the first time and the ones an older API
/// instance records during a rolling upgrade or after a rollback), in keyset batches by <c>op_id</c>, marks their sales through Sales and then sets
/// <c>sale_flagged</c>, so an operation that commits late is still found by the next run. Both steps are idempotent, so an interruption between them only
/// repeats work, and they are safe next to pushes (ADR 0017 section 15).
/// </summary>
/// <param name="session">The shared database session.</param>
/// <param name="marker">The Sales contract that sets the flag.</param>
/// <param name="logger">The logger.</param>
internal sealed class SalesSyncAppliedBackfillJob(IDbSession session, ISaleSyncMarker marker, ILogger<SalesSyncAppliedBackfillJob> logger) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "sync.sales-sync-applied-backfill";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Every(TimeSpan.FromMinutes(10));

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        Guid afterId = Guid.Empty;
        var scanned = 0;
        var marked = 0;
        while (true)
        {
            var batch = (await session.QueryAsync<OperationRow>(
                """
                SELECT op_id AS Id, document_id AS DocumentId
                  FROM sync.sync_operations
                 WHERE type = @type AND status IN ('APPLIED', 'CONFLICT') AND document_id IS NOT NULL AND NOT sale_flagged
                   AND op_id > @afterId
                 ORDER BY op_id
                 LIMIT @take
                """,
                new { type = SyncOperationTypes.SaleCompleted, afterId, take = SyncLimits.SalesBackfillBatchSize },
                cancellationToken)).ToList();
            if (batch.Count == 0)
            {
                break;
            }

            marked += await marker.MarkSyncAppliedAsync([.. batch.Select(row => row.DocumentId)], cancellationToken);
            await session.ExecuteAsync(
                "UPDATE sync.sync_operations SET sale_flagged = true WHERE op_id = ANY(@ids)",
                new { ids = batch.Select(row => row.Id).ToArray() },
                cancellationToken);
            scanned += batch.Count;
            afterId = batch[^1].Id;
        }

        if (marked > 0)
        {
            logger.LogInformation("Marked {Marked} sale(s) as pushed by a terminal out of {Scanned} sale operation(s) scanned", marked, scanned);
        }
    }

    private sealed record OperationRow(Guid Id, Guid DocumentId);
}
