// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>One catalog row in the CSV column layout (CAT-03). Streamed in SKU order.</summary>
/// <param name="Sku">The SKU.</param>
/// <param name="Name">The product name.</param>
/// <param name="CategoryPath">The path of the category.</param>
/// <param name="Barcode">The barcodes of the variant.</param>
/// <param name="Price">The selling price.</param>
/// <param name="Cost">The cost.</param>
/// <param name="TaxProfile">The name of the tax profile.</param>
/// <param name="TrackStock">Whether the stock is tracked.</param>
/// <param name="SellBy">Whether the item is sold by unit or by weight.</param>
/// <param name="Uom">The unit of measure.</param>
/// <param name="LowStockThreshold">The low-stock threshold, or null.</param>
/// <param name="Status">The lifecycle status.</param>
/// <param name="Options">The option values of the variant as <c>Talla=M;Color=Rojo</c>, empty for a product without options.</param>
public sealed record ProductExportRow(
    string Sku,
    string Name,
    string CategoryPath,
    string Barcode,
    decimal Price,
    decimal Cost,
    string TaxProfile,
    bool TrackStock,
    string SellBy,
    string Uom,
    decimal? LowStockThreshold,
    string Status,
    string Options);
