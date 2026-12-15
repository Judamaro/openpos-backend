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
    /// those of the customers merged into it (the same person: a MERGE leaves an alias from the duplicate to the customer that stays, chains included).
    /// </summary>
    /// <param name="customerId">The anonymized customer.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many conflicts changed (0 on a redelivery).</returns>
    public async Task<int> RedactForCustomerAsync(Guid customerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ids = (await session.QueryAsync<Guid>(
            """
            WITH RECURSIVE person(id, depth) AS (
                SELECT @customerId::uuid, 0
                UNION
                SELECT a.client_id, p.depth + 1
                  FROM sync.sync_id_aliases a
                  JOIN person p ON a.server_id = p.id
                 WHERE a.entity_type = @aliasType AND p.depth < @maxDepth
            )
            SELECT c.id FROM sync.sync_conflicts c
            WHERE c.kind = 'CUSTOMER_DUPLICATE' AND c.pii_redacted_at IS NULL
              AND (c.entity_id IN (SELECT id FROM person)
                   OR c.merge_target_id = @customerId
                   OR c.server_version ->> 'phone_customer_id' IN (SELECT id::text FROM person)
                   OR c.server_version ->> 'email_customer_id' IN (SELECT id::text FROM person))
            """,
            new { customerId, aliasType = SyncIdAlias.CustomerType, maxDepth = SyncLimits.MaxAliasDepth },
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
    /// The customers merged into a customer, directly or through a chain: the ids that reach it through customer aliases (the <c>person</c> set of
    /// <see cref="RedactForCustomerAsync"/>, without the customer itself) and the duplicate of every resolved MERGE conflict whose target is in that set or is the customer.
    /// Some may never have existed as a customer (an alias of an id the terminal generated): the caller only acts on the archived ones.
    /// </summary>
    /// <param name="customerId">The customer that was anonymized.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The ids of the customers merged into it.</returns>
    public async Task<IReadOnlyList<Guid>> MergedIntoAsync(Guid customerId, CancellationToken cancellationToken) =>
        (await session.QueryAsync<Guid>(
            """
            WITH RECURSIVE person(id, depth) AS (
                SELECT @customerId::uuid, 0
                UNION
                SELECT a.client_id, p.depth + 1
                  FROM sync.sync_id_aliases a
                  JOIN person p ON a.server_id = p.id
                 WHERE a.entity_type = @aliasType AND p.depth < @maxDepth
            )
            SELECT id FROM person WHERE id <> @customerId
            UNION
            SELECT c.entity_id FROM sync.sync_conflicts c
             WHERE c.kind = 'CUSTOMER_DUPLICATE' AND c.resolution = 'MERGE' AND c.entity_id <> @customerId
               AND c.merge_target_id IN (SELECT id FROM person)
            """,
            new { customerId, aliasType = SyncIdAlias.CustomerType, maxDepth = SyncLimits.MaxAliasDepth },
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
