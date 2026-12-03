// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Products;

/// <summary>Filter and page request of the product list.</summary>
/// <param name="Query">Free text matched against name, SKU and barcode, or null.</param>
/// <param name="Status">The status to keep, or null for every status.</param>
/// <param name="CategoryId">The category to keep, or null.</param>
/// <param name="Limit">The page size.</param>
/// <param name="Cursor">The cursor of the page, or null for the first one.</param>
/// <param name="Sort">The sort (<c>name</c>, <c>sku</c>, <c>price</c>, <c>created_at</c>, <c>updated_at</c>; <c>-</c> for descending), or null for the name.</param>
public sealed record ProductListFilter(string? Query, ItemStatus? Status, Guid? CategoryId, int Limit, string? Cursor, string? Sort = null);
