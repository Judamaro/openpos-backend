// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Dapper read side for products, variants and price history.</summary>
public interface IProductQueries
{
    /// <summary>Gets a product with its default variant.</summary>
    /// <param name="productId">The product id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The product, or null when it does not exist.</returns>
    Task<ProductDto?> GetAsync(Guid productId, CancellationToken cancellationToken);

    /// <summary>Lists products with cursor pagination.</summary>
    /// <param name="filter">The filter and the page request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A page of products, or <c>VALIDATION_FAILED</c> for an invalid <c>sort</c> or <c>cursor</c>.</returns>
    Task<Result<CursorPage<ProductDto>>> ListAsync(ProductListFilter filter, CancellationToken cancellationToken);

    /// <summary>Gets a variant.</summary>
    /// <param name="variantId">The variant id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The variant, or null when it does not exist.</returns>
    Task<VariantDto?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken);

    /// <summary>Lists the price history of a variant, newest first.</summary>
    /// <param name="variantId">The variant id.</param>
    /// <param name="limit">The page size.</param>
    /// <param name="cursor">The cursor of the page, or null for the first one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A page of history rows, or <c>VALIDATION_FAILED</c> for an invalid cursor.</returns>
    Task<Result<CursorPage<PriceHistoryDto>>> PriceHistoryAsync(Guid variantId, int limit, string? cursor, CancellationToken cancellationToken);
}
