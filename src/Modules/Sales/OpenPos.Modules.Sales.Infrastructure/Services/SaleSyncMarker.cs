// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Services;

/// <summary><see cref="ISaleSyncMarker"/>: one UPDATE, in the caller's transaction when there is one.</summary>
/// <param name="session">The session.</param>
internal sealed class SaleSyncMarker(IDbSession session) : ISaleSyncMarker
{
    /// <inheritdoc />
    public async Task<int> MarkSyncAppliedAsync(IReadOnlyCollection<Guid> saleIds, CancellationToken cancellationToken = default) =>
        saleIds.Count == 0
            ? 0
            : await session.ExecuteAsync("UPDATE sales.sales SET sync_applied = true WHERE id = ANY(@ids) AND NOT sync_applied", new { ids = saleIds.ToArray() }, cancellationToken);
}
