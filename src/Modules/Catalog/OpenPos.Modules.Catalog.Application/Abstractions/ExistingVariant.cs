// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Current catalog state of a SKU, as the importer compares it with the file.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="ProductId">The product.</param>
/// <param name="Sku">The SKU.</param>
/// <param name="Name">The product name.</param>
/// <param name="CategoryId">The category, or null.</param>
/// <param name="TaxProfileId">The tax profile, or null.</param>
/// <param name="TrackStock">Whether the stock is tracked.</param>
/// <param name="SellBy">Whether the item is sold by unit or by weight.</param>
/// <param name="Uom">The unit of measure.</param>
/// <param name="AllowZeroPrice">Whether a zero price is allowed.</param>
/// <param name="Price">The selling price.</param>
/// <param name="Cost">The cost.</param>
/// <param name="LowStockThreshold">The low-stock threshold, or null.</param>
/// <param name="Status">The lifecycle status.</param>
/// <param name="Barcodes">The barcodes of the variant.</param>
public sealed record ExistingVariant(
    Guid VariantId,
    Guid ProductId,
    string Sku,
    string Name,
    Guid? CategoryId,
    Guid? TaxProfileId,
    bool TrackStock,
    SellBy SellBy,
    string Uom,
    bool AllowZeroPrice,
    decimal Price,
    decimal Cost,
    decimal? LowStockThreshold,
    ItemStatus Status,
    IReadOnlyList<string> Barcodes);
