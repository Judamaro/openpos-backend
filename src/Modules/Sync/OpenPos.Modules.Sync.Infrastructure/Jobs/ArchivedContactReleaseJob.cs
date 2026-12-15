// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Jobs;

/// <summary>
/// One-shot repair for the customers merged before a merge handed the contact of the duplicate over. Its source of truth is the resolved merges: it walks the
/// <c>CUSTOMER_DUPLICATE</c> conflicts resolved as <c>MERGE</c> with a target (<c>entity_id</c> is the duplicate) in keyset batches by conflict id. For each one, in a transaction
/// of its own, it finds the customer that finally stayed (the target may itself have been merged since: the resolved MERGE conflicts are followed, never the routing aliases, one hop at a time, with a visited set and the safety bound
/// <see cref="SyncLimits.MaxMergeChainLength"/>) and asks Customers to move the document, phone and e-mail of the archived duplicate to it and clear them from the duplicate.
/// Once Customers has locked both rows the destination is resolved again: a concurrent merge of the destination either committed before (its MERGE conflict is resolved, so the work is
/// redone against the new survivor) or waits behind those locks. The contract is idempotent, so an interrupted run only repeats work. When the walk reaches the end it sets
/// <c>sync_settings.archived_contact_released_at</c> and later runs do nothing; a failure leaves the run unmarked.
/// A cycle or a broken chain (more than one outgoing merge, or a chain over the bound) is corrupted data: the record is left untouched, the run unmarked and a warning logged.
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
        var destination = await SurvivorAsync(merged, cancellationToken);
        for (var attempt = 0; attempt < SyncLimits.ArchivedContactReleaseAttempts; attempt++)
        {
            if (destination is not { } survivor)
            {
                // Cycle or broken chain: nothing is cleared, so no contact is lost, and the run stays unmarked.
                return false;
            }

            await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
            var released = await merge.ReleaseArchivedContactAsync(merged.DuplicateId, survivor, cancellationToken);
            if (released.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            // The rows are locked now: a merge of the destination that committed meanwhile has resolved its conflict, one that has not waits behind the locks.
            var current = await SurvivorAsync(merged, cancellationToken);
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
    /// The customer a merge target finally is: follows the resolved MERGE conflicts (a target that was itself merged later) one hop at a time until the id has no outgoing merge.
    /// Routing aliases are not followed: one can be reserved by an offline document match for an id that later became an unrelated customer. A customer is merged at most once, so more
    /// than one outgoing merge, a cycle or a chain over <see cref="SyncLimits.MaxMergeChainLength"/> is corrupted data and yields <c>null</c> (logged), never a guess.
    /// </summary>
    private async Task<Guid?> SurvivorAsync(MergeRow merged, CancellationToken cancellationToken)
    {
        var current = merged.TargetId;
        var visited = new HashSet<Guid> { merged.DuplicateId, current };
        for (var hop = 0; hop < SyncLimits.MaxMergeChainLength; hop++)
        {
            var next = (await session.QueryAsync<Guid>(
                """
                SELECT merge_target_id FROM sync.sync_conflicts
                 WHERE kind = 'CUSTOMER_DUPLICATE' AND status = 'RESOLVED' AND resolution = 'MERGE' AND merge_target_id IS NOT NULL AND entity_id = @current
                """,
                new { current },
                cancellationToken)).ToList();
            if (next.Count == 0)
            {
                return current;
            }

            if (next.Count > 1 || !visited.Add(next[0]))
            {
                break;
            }

            current = next[0];
        }

        logger.LogWarning("The chain of recorded merges of conflict {ConflictId} has a cycle, a fork or is over {Max} hops: its archived customer is left untouched", merged.ConflictId, SyncLimits.MaxMergeChainLength);
        return null;
    }

    private sealed record MergeRow(Guid ConflictId, Guid DuplicateId, Guid TargetId);
}
