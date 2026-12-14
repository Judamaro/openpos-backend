// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Jobs;

/// <summary>
/// Continuous, incremental repair of <c>sales.sales.sync_applied</c>, every 10 minutes: tells Sales which sales a terminal pushed, from the operation log
/// (<c>sale.completed_offline</c>, APPLIED or CONFLICT, with a document), in keyset batches by <c>(received_at, op_id)</c>. It reads the operations received
/// since <c>sync_settings.sales_sync_applied_scanned_until</c> minus <see cref="SyncLimits.SalesRepairMargin"/> (all of them the first time) and then moves the
/// mark to the latest <c>received_at</c> it saw, so it also fixes a sale committed by an older API instance during a rolling upgrade or after a rollback. The
/// update is idempotent and safe next to pushes (ADR 0017 section 15).
/// </summary>
/// <param name="settings">The settings store.</param>
/// <param name="session">The shared database session.</param>
/// <param name="marker">The Sales contract that sets the flag.</param>
/// <param name="logger">The logger.</param>
internal sealed class SalesSyncAppliedBackfillJob(ISyncSettingsStore settings, IDbSession session, ISaleSyncMarker marker, ILogger<SalesSyncAppliedBackfillJob> logger) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "sync.sales-sync-applied-backfill";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Every(TimeSpan.FromMinutes(10));

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var scannedUntil = (await settings.GetAsync(cancellationToken)).Settings.SalesSyncAppliedScannedUntil;
        var from = scannedUntil is { } mark ? mark - SyncLimits.SalesRepairMargin : (DateTimeOffset?)null;
        DateTime? maxReceivedAt = null;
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
                   AND (@from::timestamptz IS NULL OR received_at >= @from::timestamptz)
                   AND (@afterAt::timestamptz IS NULL OR (received_at, op_id) > (@afterAt::timestamptz, @afterId))
                 ORDER BY received_at, op_id
                 LIMIT @take
                """,
                new { type = SyncOperationTypes.SaleCompleted, from, afterAt, afterId, take = SyncLimits.SalesBackfillBatchSize },
                cancellationToken)).ToList();
            if (batch.Count == 0)
            {
                break;
            }

            marked += await marker.MarkSyncAppliedAsync([.. batch.Select(row => row.DocumentId)], cancellationToken);
            scanned += batch.Count;
            afterAt = batch[^1].ReceivedAt;
            afterId = batch[^1].Id;
            maxReceivedAt = batch[^1].ReceivedAt;
        }

        if (maxReceivedAt is { } latest)
        {
            await settings.AdvanceSalesSyncAppliedScannedUntilAsync(new DateTimeOffset(DateTime.SpecifyKind(latest, DateTimeKind.Utc)), cancellationToken);
        }

        if (marked > 0)
        {
            logger.LogInformation("Marked {Marked} sale(s) as pushed by a terminal out of {Scanned} sale operation(s) scanned", marked, scanned);
        }
    }

    private sealed record OperationRow(Guid Id, DateTime ReceivedAt, Guid DocumentId);
}
