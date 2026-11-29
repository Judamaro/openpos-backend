// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Products;

/// <summary>A variant as the API returns it.</summary>
/// <param name="Id">The variant.</param>
/// <param name="Sku">The SKU.</param>
/// <param name="NameSuffix">The name suffix, or null.</param>
/// <param name="Price">The selling price.</param>
/// <param name="Cost">The cost.</param>
/// <param name="IsDefault">Whether this is the default variant.</param>
/// <param name="LowStockThreshold">The low-stock threshold, or null.</param>
/// <param name="Status">The lifecycle status.</param>
/// <param name="Barcodes">The barcodes.</param>
/// <param name="Version">The version (ETag).</param>
public sealed record VariantDto(
    Guid Id,
    string Sku,
    string? NameSuffix,
    [property: MoneyString] decimal Price,
    [property: MoneyString] decimal Cost,
    bool IsDefault,
    [property: QuantityString] decimal? LowStockThreshold,
    ItemStatus Status,
    IReadOnlyList<BarcodeDto> Barcodes,
    int Version) : IVersioned;
