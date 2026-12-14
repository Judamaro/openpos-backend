// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence;

/// <summary>The backfill of <c>sales.sales.sync_applied</c> for the sales that existed before the column (ADR 0017 §15).</summary>
public static class SyncAppliedBackfill
{
    /// <summary>
    /// Marks the sales only the sync push can have produced. The online API accepts <c>offline_origin</c> and <c>client_created_at</c>, so they prove nothing;
    /// <c>catalog_snapshot_version</c>, <c>provisional_ticket_number</c>, <c>late_sync</c> and <c>clock_skew_ms</c> are set only by <c>Sale.CreateOffline</c>.
    /// A pushed sale without any of them (a ticket from a block, no catalog version, on time, no skew) cannot be told apart from the inside of this schema.
    /// </summary>
    public const string Sql =
        """
        UPDATE sales.sales
           SET sync_applied = true
         WHERE NOT sync_applied
           AND offline_origin
           AND (catalog_snapshot_version IS NOT NULL OR provisional_ticket_number IS NOT NULL OR late_sync OR clock_skew_ms IS NOT NULL)
        """;
}
