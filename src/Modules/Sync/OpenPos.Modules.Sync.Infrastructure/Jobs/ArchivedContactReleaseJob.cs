// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Jobs;

/// <summary>
/// One-shot repair for the customers merged before a merge handed the contact of the duplicate over: walks the customer aliases (<c>sync.sync_id_aliases</c>,
/// whose <c>server_id</c> is already the customer that stayed, because a merge repoints them; every merge leaves one) in keyset batches and asks Customers to move the
/// document, phone and e-mail of each archived duplicate to it and clear them from the duplicate. Each customer runs in its own transaction and the contract is
/// idempotent, so an interrupted run only repeats work. When the walk reaches the end it sets <c>sync_settings.archived_contact_released_at</c> and later runs do nothing.
/// </summary>
/// <param name="session">The shared database session.</param>
/// <param name="unitOfWork">The unit of work (one transaction per customer).</param>
/// <param name="merge">The Customers contract that moves the contact.</param>
/// <param name="logger">The logger.</param>
internal sealed class ArchivedContactReleaseJob(IDbSession session, IUnitOfWork unitOfWork, ICustomerMerge merge, ILogger<ArchivedContactReleaseJob> logger) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "sync.archived-contact-release";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Every(TimeSpan.FromMinutes(15));

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var done = await session.QueryAsync<bool>(
            "SELECT true FROM sync.sync_settings WHERE id = 1 AND archived_contact_released_at IS NOT NULL",
            null,
            cancellationToken);
        if (done.Any())
        {
            return;
        }

        Guid afterId = Guid.Empty;
        var scanned = 0;
        var failed = 0;
        while (true)
        {
            var batch = (await session.QueryAsync<AliasRow>(
                """
                SELECT client_id AS ClientId, server_id AS ServerId
                  FROM sync.sync_id_aliases
                 WHERE entity_type = @type AND client_id > @afterId AND client_id <> server_id
                 ORDER BY client_id
                 LIMIT @take
                """,
                new { type = SyncIdAlias.CustomerType, afterId, take = SyncLimits.ArchivedContactBatchSize },
                cancellationToken)).ToList();
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var alias in batch)
            {
                await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
                var released = await merge.ReleaseArchivedContactAsync(alias.ClientId, alias.ServerId, cancellationToken);
                if (released.IsSuccess)
                {
                    await transaction.CommitAsync(cancellationToken);
                }
                else
                {
                    // Retryable (the contact changed under the locks): the transaction rolls back and the run is left unmarked so the next one tries again.
                    failed++;
                    await transaction.RollbackAsync(cancellationToken);
                }
            }

            scanned += batch.Count;
            afterId = batch[^1].ClientId;
        }

        if (failed > 0)
        {
            logger.LogWarning("The release of the contact of archived customers left {Failed} alias(es) for the next run", failed);
            return;
        }

        await session.ExecuteAsync(
            """
            INSERT INTO sync.sync_settings (id, ticket_block_size, conflict_pii_retention_days, created_at, updated_at, version, archived_contact_released_at)
            VALUES (1, @blockSize, @retentionDays, now(), now(), 1, now())
            ON CONFLICT (id) DO UPDATE SET archived_contact_released_at = now()
            """,
            new { blockSize = SyncLimits.DefaultTicketBlockSize, retentionDays = SyncLimits.DefaultConflictPiiRetentionDays },
            cancellationToken);
        logger.LogInformation("Released the contact of the archived customers behind {Scanned} alias(es)", scanned);
    }

    private sealed record AliasRow(Guid ClientId, Guid ServerId);
}
