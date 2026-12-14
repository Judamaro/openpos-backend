// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Jobs;

/// <summary>
/// One-shot, every 10 minutes until it finishes: tells Sales which of the sales that existed before <c>sales.sales.sync_applied</c> a terminal pushed, from the
/// operation log (<c>sale.completed_offline</c>, APPLIED or CONFLICT, with a document), in keyset batches by <c>(received_at, id)</c>. The completion is stored
/// in <c>sync_settings.sales_sync_applied_backfilled_at</c> and nothing runs after that. Safe next to pushes: they already set the flag and the update is idempotent (ADR 0017 section 15).
/// </summary>
/// <param name="settings">The settings store.</param>
/// <param name="session">The shared database session.</param>
/// <param name="marker">The Sales contract that sets the flag.</param>
/// <param name="clock">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class SalesSyncAppliedBackfillJob(ISyncSettingsStore settings, IDbSession session, ISaleSyncMarker marker, IClock clock, ILogger<SalesSyncAppliedBackfillJob> logger) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "sync.sales-sync-applied-backfill";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Every(TimeSpan.FromMinutes(10));

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        if ((await settings.GetAsync(cancellationToken)).Settings.SalesSyncAppliedBackfilledAt is not null)
        {
            return;
        }

        DateTime? afterAt = null;
        Guid afterId = Guid.Empty;
        var scanned = 0;
        var marked = 0;
        while (true)
        {
            var batch = (await session.QueryAsync<OperationRow>(
                """
                SELECT op_id AS Id, received_at AS ReceivedAt, document_id AS DocumentId
                  FROM sync.sync_operations
                 WHERE type = @type AND status IN ('APPLIED', 'CONFLICT') AND document_id IS NOT NULL
                   AND (@afterAt::timestamptz IS NULL OR (received_at, op_id) > (@afterAt::timestamptz, @afterId))
                 ORDER BY received_at, op_id
                 LIMIT @take
                """,
                new { type = SyncOperationTypes.SaleCompleted, afterAt, afterId, take = SyncLimits.SalesBackfillBatchSize },
                cancellationToken)).ToList();
            if (batch.Count == 0)
            {
                break;
            }

            marked += await marker.MarkSyncAppliedAsync([.. batch.Select(row => row.DocumentId)], cancellationToken);
            scanned += batch.Count;
            afterAt = batch[^1].ReceivedAt;
            afterId = batch[^1].Id;
        }

        await settings.MarkSalesSyncAppliedBackfilledAsync(clock.UtcNow, cancellationToken);
        logger.LogInformation("Marked {Marked} sale(s) as pushed by a terminal out of {Scanned} sale operation(s); the backfill of sync_applied is done", marked, scanned);
    }

    private sealed record OperationRow(Guid Id, DateTime ReceivedAt, Guid DocumentId);
}
