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
/// <param name="OptionValues">The value of each option axis, in axis order (empty for a product without options).</param>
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
    IReadOnlyList<VariantOptionValueDto> OptionValues,
    int Version) : IVersioned;

/// <summary>The value a variant takes on one option axis.</summary>
/// <param name="OptionId">The axis.</param>
/// <param name="Option">The name of the axis.</param>
/// <param name="ValueId">The value.</param>
/// <param name="Value">The text of the value.</param>
public sealed record VariantOptionValueDto(Guid OptionId, string Option, Guid ValueId, string Value);

/// <summary>A value of an option axis.</summary>
/// <param name="Id">The value.</param>
/// <param name="Value">The text.</param>
/// <param name="SortOrder">The position among the values of the axis.</param>
public sealed record ProductOptionValueDto(Guid Id, string Value, int SortOrder);

/// <summary>An option axis of a product with its values.</summary>
/// <param name="Id">The axis.</param>
/// <param name="Name">The name.</param>
/// <param name="Position">The position among the axes, 1 to 3.</param>
/// <param name="Values">The values, in order.</param>
public sealed record ProductOptionDto(Guid Id, string Name, int Position, IReadOnlyList<ProductOptionValueDto> Values);
