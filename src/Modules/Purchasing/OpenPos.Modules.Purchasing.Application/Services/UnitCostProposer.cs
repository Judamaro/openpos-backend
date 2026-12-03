// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Services;

/// <summary>Proposes the unit cost of a line that does not state one (COM-02 RN-5): the last cost of the supplier for the variant, else the cost of the catalog.</summary>
/// <param name="supplierProducts">Supplier product repository.</param>
internal sealed class UnitCostProposer(ISupplierProductRepository supplierProducts)
{
    /// <summary>Returns the last cost per variant of the supplier; the caller falls back to the catalog cost.</summary>
    /// <param name="supplierId">The supplier.</param>
    /// <param name="variantIds">The variants that need a proposal.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The last cost per variant (variants without one are absent).</returns>
    public Task<IReadOnlyDictionary<Guid, decimal>> SupplierCostsAsync(Guid supplierId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken) =>
        variantIds.Count == 0
            ? Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>())
            : supplierProducts.GetLastCostsAsync(supplierId, variantIds, cancellationToken);

    /// <summary>Picks the cost of a line: the one given, else the supplier's last cost, else the catalog cost.</summary>
    /// <param name="given">The cost of the request, if any.</param>
    /// <param name="supplierCost">The last cost of the supplier for the variant, if any.</param>
    /// <param name="variant">The catalog variant.</param>
    /// <returns>The unit cost to use.</returns>
    public static decimal Pick(decimal? given, decimal? supplierCost, SellableVariant variant) => given ?? supplierCost ?? variant.Cost;
}
