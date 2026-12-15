// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Services;

/// <summary>
/// Removes the personal data that <c>CUSTOMER_DUPLICATE</c> conflicts copied from the terminal (ADR 0017 section 13): when the customer is anonymized and,
/// for the resolved ones, after the retention period. Each redacted conflict changes its version, so the ETag of an open one moves.
/// </summary>
/// <param name="db">The Sync context.</param>
/// <param name="session">The shared database session.</param>
internal sealed class ConflictPiiRedactor(SyncDbContext db, IDbSession session)
{
    /// <summary>
    /// Redacts the open and resolved conflicts of a customer: the one created offline (<c>entity_id</c>), those where it held the phone or the e-mail, and
    /// those of the customers merged into it (the same person by a recorded decision: the resolved MERGE conflicts, chains of any length). The walk has no depth limit
    /// (a survivor can be merged again and again) and still ends on corrupted data: <c>UNION</c> discards the ids already reached, so a cycle adds no new row. The status of the customers on the way
    /// (anonymized, archived) does not stop it. Routing aliases are not followed: an alias can be
    /// reserved by an offline document match for an id that later became an unrelated customer, so it does not prove the same person.
    /// </summary>
    /// <param name="customerId">The anonymized customer.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many conflicts changed (0 on a redelivery).</returns>
    public async Task<int> RedactForCustomerAsync(Guid customerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ids = (await session.QueryAsync<Guid>(
            """
            WITH RECURSIVE person(id) AS (
                SELECT @customerId::uuid
                UNION
                SELECT m.entity_id
                  FROM sync.sync_conflicts m
                  JOIN person p ON m.merge_target_id = p.id
                 WHERE m.kind = 'CUSTOMER_DUPLICATE' AND m.status = 'RESOLVED' AND m.resolution = 'MERGE'
            )
            SELECT c.id FROM sync.sync_conflicts c
            WHERE c.kind = 'CUSTOMER_DUPLICATE' AND c.pii_redacted_at IS NULL
              AND (c.entity_id IN (SELECT id FROM person)
                   OR c.merge_target_id = @customerId
                   OR c.server_version ->> 'phone_customer_id' IN (SELECT id::text FROM person)
                   OR c.server_version ->> 'email_customer_id' IN (SELECT id::text FROM person))
            """,
            new { customerId },
            cancellationToken)).ToList();
        if (ids.Count == 0)
        {
            return 0;
        }

        var conflicts = await db.Conflicts.AsTracking().Where(conflict => ids.Contains(conflict.Id)).ToListAsync(cancellationToken);
        var changed = conflicts.Count(conflict => conflict.RedactPersonalData(now));
        await db.SaveChangesAsync(cancellationToken);
        return changed;
    }

    /// <summary>
    /// The customers merged into a customer, directly or through a chain of resolved MERGE conflicts (the <c>person</c> set of <see cref="RedactForCustomerAsync"/>,
    /// without the customer itself), with no depth limit: <c>UNION</c> over the id alone ends a cycle. Only recorded merges count, never routing aliases, so an unrelated customer is never selected; the caller only acts on the archived ones.
    /// </summary>
    /// <param name="customerId">The customer that was anonymized.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The ids of the customers merged into it.</returns>
    public async Task<IReadOnlyList<Guid>> MergedIntoAsync(Guid customerId, CancellationToken cancellationToken) =>
        (await session.QueryAsync<Guid>(
            """
            WITH RECURSIVE person(id) AS (
                SELECT @customerId::uuid
                UNION
                SELECT m.entity_id
                  FROM sync.sync_conflicts m
                  JOIN person p ON m.merge_target_id = p.id
                 WHERE m.kind = 'CUSTOMER_DUPLICATE' AND m.status = 'RESOLVED' AND m.resolution = 'MERGE'
            )
            SELECT id FROM person WHERE id <> @customerId
            """,
            new { customerId },
            cancellationToken)).ToList();

    /// <summary>Redacts one batch of the resolved conflicts that were resolved before the cutoff and are not redacted yet.</summary>
    /// <param name="resolvedBefore">The cutoff: resolved before this instant.</param>
    /// <param name="batchSize">Most conflicts to take.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many conflicts the batch held (equal to <paramref name="batchSize"/> when there may be more).</returns>
    public async Task<int> RedactResolvedBeforeAsync(DateTimeOffset resolvedBefore, int batchSize, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var conflicts = await db.Conflicts.AsTracking()
            .Where(conflict => conflict.Kind == SyncConflictKinds.CustomerDuplicate
                && conflict.Status == SyncConflict.Resolved
                && conflict.PiiRedactedAt == null
                && conflict.ResolvedAt < resolvedBefore)
            .OrderBy(conflict => conflict.ResolvedAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
        foreach (var conflict in conflicts)
        {
            conflict.RedactPersonalData(now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return conflicts.Count;
    }
}
