// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>
/// Snapshot of a sellable variant (spec CAT-01 / POS-04 inputs). Prices follow <c>prices_include_tax</c> of the business settings;
/// the cost is always net. Immutable and detached: callers must not cache it across requests.
/// </summary>
/// <param name="VariantId">The variant.</param>
/// <param name="ProductId">The product the variant belongs to.</param>
/// <param name="CategoryId">The category of the product, or null.</param>
/// <param name="Sku">The SKU.</param>
/// <param name="DisplayName">The product name with the variant suffix.</param>
/// <param name="Price">The selling price.</param>
/// <param name="Cost">The net cost.</param>
/// <param name="TrackStock">Whether the stock is tracked.</param>
/// <param name="SellBy">Whether the item is sold by unit or by weight.</param>
/// <param name="Uom">The unit of measure.</param>
/// <param name="AllowNegativeStock">Whether the stock may go negative.</param>
/// <param name="AllowZeroPrice">Whether a zero price is allowed.</param>
/// <param name="NoDiscount">Whether discounts are blocked.</param>
/// <param name="IsActive">Whether the variant and its product are active (not archived).</param>
/// <param name="IsDeleted">Whether the variant or its product was soft-deleted.</param>
/// <param name="LowStockThreshold">The low-stock threshold, or null.</param>
/// <param name="TaxProfileId">The tax profile assigned to the product, or null to inherit.</param>
public sealed record SellableVariant(
    Guid VariantId,
    Guid ProductId,
    Guid? CategoryId,
    string Sku,
    string DisplayName,
    decimal Price,
    decimal Cost,
    bool TrackStock,
    SellBy SellBy,
    string Uom,
    bool AllowNegativeStock,
    bool AllowZeroPrice,
    bool NoDiscount,
    bool IsActive,
    bool IsDeleted,
    decimal? LowStockThreshold,
    Guid? TaxProfileId);
