// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Jobs;

/// <summary>
/// One-shot repair for the customers merged before a merge handed the contact of the duplicate over. Its source of truth is the resolved merges: it walks the
/// <c>CUSTOMER_DUPLICATE</c> conflicts resolved as <c>MERGE</c> with a target (<c>entity_id</c> is the duplicate) in keyset batches by conflict id. For each one, in a transaction
/// of its own, it finds the customer that finally stayed (the target may itself have been merged since: the resolved MERGE conflicts are followed, never the routing aliases, at most
/// <see cref="SyncLimits.MaxAliasDepth"/> hops) and asks Customers to move the document, phone and e-mail of the archived duplicate to it and clear them from the duplicate.
/// Once Customers has locked both rows the destination is resolved again: a concurrent merge of the destination either committed before (its MERGE conflict is resolved, so the work is
/// redone against the new survivor) or waits behind those locks. The contract is idempotent, so an interrupted run only repeats work. When the walk reaches the end it sets
/// <c>sync_settings.archived_contact_released_at</c> and later runs do nothing; a failure leaves the run unmarked.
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
            var batch = (await session.QueryAsync<MergeRow>(
                """
                SELECT id AS ConflictId, entity_id AS DuplicateId, merge_target_id AS TargetId
                  FROM sync.sync_conflicts
                 WHERE kind = 'CUSTOMER_DUPLICATE' AND resolution = 'MERGE' AND merge_target_id IS NOT NULL AND id > @afterId
                 ORDER BY id
                 LIMIT @take
                """,
                new { afterId, take = SyncLimits.ArchivedContactBatchSize },
                cancellationToken)).ToList();
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var merged in batch)
            {
                if (!await ReleaseAsync(merged, cancellationToken))
                {
                    // Retryable (the contact changed under the locks, or the survivor kept moving): the run is left unmarked so the next one tries again.
                    failed++;
                }
            }

            scanned += batch.Count;
            afterId = batch[^1].ConflictId;
        }

        if (failed > 0)
        {
            logger.LogWarning("The release of the contact of archived customers left {Failed} merge(s) for the next run", failed);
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
        logger.LogInformation("Released the contact of the archived customers of {Scanned} merge(s)", scanned);
    }

    /// <summary>Releases the contact of one archived duplicate to the customer that finally stayed, in its own transaction (retried when that customer changes under the locks).</summary>
    private async Task<bool> ReleaseAsync(MergeRow merged, CancellationToken cancellationToken)
    {
        var destination = await SurvivorAsync(merged.TargetId, cancellationToken);
        for (var attempt = 0; attempt < SyncLimits.MaxAliasDepth; attempt++)
        {
            await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
            var released = await merge.ReleaseArchivedContactAsync(merged.DuplicateId, destination, cancellationToken);
            if (released.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            // The rows are locked now: a merge of the destination that committed meanwhile has resolved its conflict, one that has not waits behind the locks.
            var current = await SurvivorAsync(merged.TargetId, cancellationToken);
            if (current == destination)
            {
                await transaction.CommitAsync(cancellationToken);
                return true;
            }

            await transaction.RollbackAsync(cancellationToken);
            destination = current;
        }

        return false;
    }

    /// <summary>
    /// The customer a merge target finally is: follows the resolved MERGE conflicts (a target that was itself merged later), at most <see cref="SyncLimits.MaxAliasDepth"/> hops.
    /// Routing aliases are not followed: one can be reserved by an offline document match for an id that later became an unrelated customer.
    /// </summary>
    private async Task<Guid> SurvivorAsync(Guid targetId, CancellationToken cancellationToken) =>
        (await session.QueryAsync<Guid>(
            """
            WITH RECURSIVE chain(id, depth) AS (
                SELECT @targetId::uuid, 0
                UNION ALL
                SELECT m.merge_target_id, c.depth + 1
                  FROM sync.sync_conflicts m
                  JOIN chain c ON m.entity_id = c.id
                 WHERE m.kind = 'CUSTOMER_DUPLICATE' AND m.status = 'RESOLVED' AND m.resolution = 'MERGE' AND m.merge_target_id IS NOT NULL
                   AND m.merge_target_id <> m.entity_id AND c.depth < @maxDepth
            )
            SELECT id FROM chain ORDER BY depth DESC LIMIT 1
            """,
            new { targetId, maxDepth = SyncLimits.MaxAliasDepth },
            cancellationToken)).Single();

    private sealed record MergeRow(Guid ConflictId, Guid DuplicateId, Guid TargetId);
}
