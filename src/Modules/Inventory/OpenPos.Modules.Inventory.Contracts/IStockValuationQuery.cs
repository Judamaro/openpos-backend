// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Contracts;

/// <summary>One stock level as the valuation report reads it (REP-05).</summary>
/// <param name="BranchId">The branch.</param>
/// <param name="VariantId">The variant.</param>
/// <param name="OnHand">The units on hand (negative when stock was oversold).</param>
/// <param name="AvgCost">The weighted average cost per unit; 0 when the stock has no cost yet.</param>
public sealed record StockValuationRow(Guid BranchId, Guid VariantId, decimal OnHand, decimal AvgCost);

/// <summary>Public API of Inventory for the inventory valuation report (REP-05): the current stock levels with their average cost.</summary>
public interface IStockValuationQuery
{
    /// <summary>Lists every stock level (branch and variant) with its quantity and average cost.</summary>
    /// <param name="branchIds">Only these branches, or null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The stock levels.</returns>
    Task<IReadOnlyList<StockValuationRow>> ListAsync(IReadOnlyCollection<Guid>? branchIds, CancellationToken cancellationToken = default);
}
