// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Services;

/// <summary>Loads the variants a purchasing document names and checks that goods can be bought into stock: they exist, are not deleted and track stock (NOT_TRACKED).</summary>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
internal sealed class PurchasableVariantLoader(ICatalogReader catalog)
{
    /// <summary>Checks the variants, in the order of <paramref name="variantIds"/>, and returns them.</summary>
    /// <param name="variantIds">The variants of the document lines, one per line, in line order.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The variants by id, VALIDATION_FAILED on the first line whose variant does not exist, or NOT_TRACKED.</returns>
    public async Task<Result<IReadOnlyDictionary<Guid, SellableVariant>>> LoadAsync(IReadOnlyList<Guid> variantIds, CancellationToken cancellationToken)
    {
        var variants = await catalog.GetVariantsAsync([.. variantIds.Where(id => id != Guid.Empty).Distinct()], cancellationToken);
        for (var index = 0; index < variantIds.Count; index++)
        {
            if (!variants.TryGetValue(variantIds[index], out var variant) || variant.IsDeleted)
            {
                return PurchaseOrderErrors.UnknownVariant(index);
            }

            if (!variant.TrackStock)
            {
                return PurchaseOrderErrors.NotTracked(variant.Sku);
            }
        }

        return Result<IReadOnlyDictionary<Guid, SellableVariant>>.Success(variants);
    }
}
