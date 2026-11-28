// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Inventory.Contracts;

/// <summary>
/// Public API of the Inventory module: stock that can be sold per variant in a branch. Catalog (POS search, CAT-04) consumes it;
/// until Inventory ships, Catalog registers a null implementation (<c>TryAdd</c>) that reports nothing, and Inventory replaces it.
/// Joins the caller's transaction.
/// </summary>
public interface IStockAvailabilityQuery
{
    /// <summary>
    /// The available quantity of each requested variant in <paramref name="branchId"/>. Variants that do not track stock, or that have no
    /// stock row yet, may be omitted from the result; the caller treats a missing entry as "unknown / not applicable".
    /// </summary>
    /// <param name="branchId">The branch.</param>
    /// <param name="variantIds">The variants to look up.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Available quantity per variant that has a stock row.</returns>
    Task<IReadOnlyDictionary<Guid, decimal>> GetAvailableAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken = default);
}
