// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="IStockAlertQuery"/>.</summary>
/// <param name="session">The database session.</param>
internal sealed class StockAlertQuery(IDbSession session) : IStockAlertQuery
{
    /// <inheritdoc />
    public async Task<int> CountActiveAsync(IReadOnlyCollection<Guid>? branchIds, CancellationToken cancellationToken = default) =>
        await session.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM inventory.stock_alerts WHERE status = 'ACTIVE' AND (@branchIds::uuid[] IS NULL OR branch_id = ANY(@branchIds))",
            new { branchIds = branchIds?.ToArray() },
            cancellationToken);
}
