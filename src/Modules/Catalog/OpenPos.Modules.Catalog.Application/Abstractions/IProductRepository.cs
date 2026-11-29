// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Persistence port of products and their variants.</summary>
public interface IProductRepository
{
    /// <summary>Starts tracking a new product with its default variant.</summary>
    /// <param name="product">The product.</param>
    /// <param name="variant">The default variant.</param>
    void Add(Product product, ProductVariant variant);

    /// <summary>Starts tracking a price history row.</summary>
    /// <param name="entry">The row.</param>
    void AddPriceHistory(PriceHistoryEntry entry);

    /// <summary>Gets a product, tracked.</summary>
    /// <param name="id">The product id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The product, or null when it does not exist.</returns>
    Task<Product?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Gets the default variant of a product, tracked.</summary>
    /// <param name="productId">The product id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The variant, or null when it does not exist.</returns>
    Task<ProductVariant?> GetDefaultVariantAsync(Guid productId, CancellationToken cancellationToken);

    /// <summary>Gets a variant and its product, tracked.</summary>
    /// <param name="variantId">The variant id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The variant and its product, or null when the variant does not exist.</returns>
    Task<(ProductVariant Variant, Product Product)?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken);

    /// <summary>Tells whether a SKU is in use.</summary>
    /// <param name="sku">The SKU.</param>
    /// <param name="exceptVariantId">A variant to ignore, or null.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when another variant uses the SKU.</returns>
    Task<bool> SkuExistsAsync(string sku, Guid? exceptVariantId, CancellationToken cancellationToken);

    /// <summary>Owners of the given barcodes (any variant that is not soft-deleted).</summary>
    /// <param name="codes">The barcodes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The owners of the barcodes that are in use.</returns>
    Task<IReadOnlyList<BarcodeOwner>> FindBarcodeOwnersAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    /// <summary>Gets products and variants by variant id, tracked.</summary>
    /// <param name="variantIds">The variant ids.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The pairs found.</returns>
    Task<IReadOnlyList<(Product Product, ProductVariant Variant)>> GetByVariantIdsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken);
}
