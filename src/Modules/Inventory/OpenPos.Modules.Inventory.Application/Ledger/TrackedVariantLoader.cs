// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Ledger;

/// <summary>Loads the variants a stock document names and checks they can move stock: they exist, are not deleted and track stock.</summary>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
public sealed class TrackedVariantLoader(ICatalogReader catalog)
{
    /// <summary>Variants must exist, be live and track stock (NOT_TRACKED); returns them for later use.</summary>
    /// <param name="variantIds">The variants of the document lines.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The variants by id, or the first failure.</returns>
    public async Task<Result<IReadOnlyDictionary<Guid, SellableVariant>>> LoadAsync(IEnumerable<Guid> variantIds, CancellationToken cancellationToken)
    {
        var ids = variantIds.Distinct().ToArray();
        var variants = await catalog.GetVariantsAsync(ids, cancellationToken);
        foreach (var id in ids)
        {
            if (!variants.TryGetValue(id, out var variant))
            {
                return StockLevelErrors.VariantNotFound(id);
            }

            if (variant.IsDeleted)
            {
                return StockLevelErrors.VariantDeleted(variant.Sku);
            }

            if (!variant.TrackStock)
            {
                return StockLevelErrors.NotTracked(variant.Sku);
            }
        }

        return Result<IReadOnlyDictionary<Guid, SellableVariant>>.Success(variants);
    }
}
