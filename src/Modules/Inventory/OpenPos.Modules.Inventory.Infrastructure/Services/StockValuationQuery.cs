// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="IStockValuationQuery"/>.</summary>
/// <param name="session">The database session.</param>
internal sealed class StockValuationQuery(IDbSession session) : IStockValuationQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<StockValuationRow>> ListAsync(IReadOnlyCollection<Guid>? branchIds, CancellationToken cancellationToken = default) =>
        [.. await session.QueryAsync<StockValuationRow>(
            """
            SELECT branch_id AS BranchId, variant_id AS VariantId, on_hand AS OnHand, avg_cost AS AvgCost
              FROM inventory.stock_levels
             WHERE @branchIds::uuid[] IS NULL OR branch_id = ANY(@branchIds)
             ORDER BY branch_id, variant_id
            """,
            new { branchIds = branchIds?.ToArray() },
            cancellationToken)];
}
