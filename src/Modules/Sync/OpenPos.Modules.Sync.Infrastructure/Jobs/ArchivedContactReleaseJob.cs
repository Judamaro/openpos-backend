// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Jobs;

/// <summary>
/// One-shot repair for what 0.6.x left behind. It does two things before it marks its completion. First, the customers merged before a merge handed the contact of the duplicate over. Its source of truth is the resolved merges: it walks the
/// <c>CUSTOMER_DUPLICATE</c> conflicts resolved as <c>MERGE</c> with a target (<c>entity_id</c> is the duplicate) in keyset batches by conflict id. For each one, in a transaction
/// of its own, it finds the customer that finally stayed (the target may itself have been merged since: the resolved MERGE conflicts are followed, never the routing aliases, one hop at a time, with a visited set and no hop limit: every hop adds a new id, so a cycle is always detected and the walk always ends) and asks Customers to move the document, phone and e-mail of the archived duplicate to it and clear them from the duplicate.
/// When a customer on the way is anonymized (0.6.x could anonymize an archived intermediate), the first one is taken instead and Customers anonymizes the duplicate: an erasure is never bypassed.
/// Once Customers has locked both rows the destination is resolved again: a concurrent merge of the destination either committed before (its MERGE conflict is resolved, so the work is
/// redone against the new survivor) or waits behind those locks. The contract is idempotent, so an interrupted run only repeats work.
/// Second, the redaction backfill: customers anonymized under 0.6.x never had the personal data copied in the <c>client_version</c> of their <c>CUSTOMER_DUPLICATE</c> conflicts redacted
/// (the redaction is triggered by the anonymization event, which 0.6.x does not consume, and the retention job only handles resolved conflicts), so their open conflicts would keep it forever.
/// It walks, in keyset batches, the distinct customer ids that the conflicts not redacted yet reference (<c>entity_id</c>, <c>merge_target_id</c>, the phone and e-mail owners of <c>server_version</c>),
/// asks Customers which are anonymized and runs <see cref="ConflictPiiRedactor.RedactForCustomerAsync"/> for each one in a transaction of its own (idempotent).
/// When both walks reach the end it sets <c>sync_settings.archived_contact_released_at</c> and later runs do nothing; a failure (an exception included) leaves the run unmarked.
/// A cycle or a broken chain (more than one outgoing merge) is corrupted data: the record is left untouched, the run unmarked and a warning logged.
/// </summary>
/// <param name="session">The shared database session.</param>
/// <param name="unitOfWork">The unit of work (one transaction per customer).</param>
/// <param name="merge">The Customers contract that moves the contact.</param>
/// <param name="customers">The Customers contract that tells which customers are anonymized.</param>
/// <param name="redactor">The redaction of the personal data of conflicts.</param>
/// <param name="clock">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class ArchivedContactReleaseJob(
    IDbSession session,
    IUnitOfWork unitOfWork,
    ICustomerMerge merge,
    ICustomerDirectory customers,
    ConflictPiiRedactor redactor,
    IClock clock,
    ILogger<ArchivedContactReleaseJob> logger) : IScheduledJob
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

        var redactionFailed = await RedactLegacyAsync(cancellationToken);
        if (failed > 0 || redactionFailed > 0)
        {
            logger.LogWarning(
                "The release of the contact of archived customers left {Failed} merge(s) and the redaction of conflicts of anonymized customers left {RedactionFailed} customer(s) for the next run",
                failed,
                redactionFailed);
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

    /// <summary>
    /// Redacts the conflicts of the customers anonymized before the redaction existed. Walks, in keyset batches, the distinct customer ids that the conflicts not redacted yet reference
    /// (a malformed id in <c>server_version</c> is ignored) and the customers they were merged into (resolved MERGE conflicts, any depth), and redacts for the anonymized ones, each in its own
    /// transaction: the redaction of an anonymized customer also covers the customers merged into it.
    /// </summary>
    /// <returns>How many customers failed (their conflicts stay unredacted and the run unmarked).</returns>
    private async Task<int> RedactLegacyAsync(CancellationToken cancellationToken)
    {
        const string uuidPattern = "'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$'";
        var afterId = Guid.Empty;
        var failed = 0;
        var redacted = 0;
        while (true)
        {
            // CASE guarantees the cast only runs for text that is a uuid. The referenced customers are extended forward along the resolved MERGE conflicts:
            // 0.6.x let an archived intermediate of a chain be anonymized, and its redaction reaches back to the customers merged into it even when the only
            // conflicts that name it were already redacted. UNION over the id ends a cycle.
            var ids = (await session.QueryAsync<Guid>(
                $"""
                WITH RECURSIVE ref(id) AS (
                    SELECT r.id
                      FROM sync.sync_conflicts c
                     CROSS JOIN LATERAL (VALUES
                            (c.entity_id),
                            (c.merge_target_id),
                            (CASE WHEN c.server_version ->> 'phone_customer_id' ~ {uuidPattern} THEN (c.server_version ->> 'phone_customer_id')::uuid END),
                            (CASE WHEN c.server_version ->> 'email_customer_id' ~ {uuidPattern} THEN (c.server_version ->> 'email_customer_id')::uuid END)) AS r(id)
                     WHERE c.kind = 'CUSTOMER_DUPLICATE' AND c.pii_redacted_at IS NULL AND r.id IS NOT NULL
                    UNION
                    SELECT m.merge_target_id
                      FROM sync.sync_conflicts m
                      JOIN ref ON m.entity_id = ref.id
                     WHERE m.kind = 'CUSTOMER_DUPLICATE' AND m.status = 'RESOLVED' AND m.resolution = 'MERGE' AND m.merge_target_id IS NOT NULL
                )
                SELECT id FROM ref
                 WHERE id > @afterId
                 ORDER BY id
                 LIMIT @take
                """,
                new { afterId, take = SyncLimits.ArchivedContactBatchSize },
                cancellationToken)).ToList();
            if (ids.Count == 0)
            {
                break;
            }

            // Read inside a transaction: the Customers context has no live one after the previous commit and would try to reuse the completed transaction.
            IReadOnlyDictionary<Guid, CustomerSummary> found;
            await using (var lookup = await unitOfWork.BeginAsync(cancellationToken: cancellationToken))
            {
                found = await customers.GetManyAsync(ids, cancellationToken);
                await lookup.CommitAsync(cancellationToken);
            }

            foreach (var id in ids.Where(id => found.TryGetValue(id, out var customer) && customer.IsAnonymized))
            {
                try
                {
                    await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
                    redacted += await redactor.RedactForCustomerAsync(id, clock.UtcNow, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    failed++;
                    logger.LogError(exception, "The redaction of the conflicts of anonymized customer {CustomerId} failed: left for the next run", id);
                }
            }

            afterId = ids[^1];
        }

        if (redacted > 0)
        {
            logger.LogInformation("Redacted {Redacted} conflict(s) of customers anonymized before the redaction existed", redacted);
        }

        return failed;
    }

    /// <summary>Releases the contact of one archived duplicate to the customer that finally stayed, in its own transaction (retried when that customer changes under the locks).</summary>
    private async Task<bool> ReleaseAsync(MergeRow merged, CancellationToken cancellationToken)
    {
        Guid? destination;
        await using (var lookup = await unitOfWork.BeginAsync(cancellationToken: cancellationToken))
        {
            destination = await DestinationAsync(merged, cancellationToken);
            await lookup.CommitAsync(cancellationToken);
        }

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
            var current = await DestinationAsync(merged, cancellationToken);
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
    /// Where the contact of the archived duplicate goes: the first anonymized customer on the path of recorded merges from its target to the customer that finally stayed,
    /// or that customer when none is. Anonymizing a customer erases the customers merged into it (the cascade of this version), and 0.6.x could anonymize an archived
    /// intermediate of a chain: its erasure covers the duplicate, so the contact is not handed on to the survivor past it. Customers anonymizes the archived duplicate
    /// when the destination is anonymized. <c>null</c> on a cycle or a fork.
    /// </summary>
    private async Task<Guid?> DestinationAsync(MergeRow merged, CancellationToken cancellationToken)
    {
        if (await PathAsync(merged, cancellationToken) is not { } path)
        {
            return null;
        }

        var found = await customers.GetManyAsync(path, cancellationToken);
        var anonymized = path.FirstOrDefault(id => found.TryGetValue(id, out var customer) && customer.IsAnonymized);
        return anonymized != Guid.Empty ? anonymized : path[^1];
    }

    /// <summary>
    /// The customers a merge target goes through, from the target to the customer it finally is: follows the resolved MERGE conflicts (a target that was itself merged later) one hop at a time until the id has no outgoing merge.
    /// Routing aliases are not followed: one can be reserved by an offline document match for an id that later became an unrelated customer. A customer is merged at most once, so more
    /// than one outgoing merge or a cycle is corrupted data and yields <c>null</c> (logged), never a guess. There is no hop limit: every hop adds a new id to the visited set, so a cycle is detected
    /// and the walk always ends.
    /// </summary>
    private async Task<IReadOnlyList<Guid>?> PathAsync(MergeRow merged, CancellationToken cancellationToken)
    {
        var current = merged.TargetId;
        var path = new List<Guid> { current };
        var visited = new HashSet<Guid> { merged.DuplicateId, current };
        while (true)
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
                return path;
            }

            if (next.Count > 1 || !visited.Add(next[0]))
            {
                logger.LogWarning("The chain of recorded merges of conflict {ConflictId} has a cycle or a fork: its archived customer is left untouched", merged.ConflictId);
                return null;
            }

            current = next[0];
            path.Add(current);
        }
    }

    private sealed record MergeRow(Guid ConflictId, Guid DuplicateId, Guid TargetId);
}
