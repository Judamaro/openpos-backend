// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Products;

/// <summary>A product with its default variant as the API returns it.</summary>
/// <param name="Id">The product.</param>
/// <param name="CategoryId">The category, or null.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description.</param>
/// <param name="Brand">The brand.</param>
/// <param name="TaxProfileId">The tax profile, or null to inherit.</param>
/// <param name="TrackStock">Whether the stock is tracked.</param>
/// <param name="SellBy">Whether the product is sold by unit or by weight.</param>
/// <param name="Uom">The unit of measure.</param>
/// <param name="AllowZeroPrice">Whether a zero price is allowed.</param>
/// <param name="AllowNegativeStock">Whether the stock may go negative.</param>
/// <param name="NoDiscount">Whether discounts are blocked.</param>
/// <param name="ImageAssetId">The image asset, or null.</param>
/// <param name="Status">The lifecycle status.</param>
/// <param name="Variant">The default variant.</param>
/// <param name="Options">The option axes of the product (empty when it has none).</param>
/// <param name="Variants">Every variant that is not deleted, default first.</param>
/// <param name="ModifierGroups">The active modifier groups assigned to the product in presentation order, with their active options (CAT-05).</param>
/// <param name="UpdatedAt">The last update.</param>
/// <param name="Version">The version (ETag).</param>
public sealed record ProductDto(
    Guid Id,
    Guid? CategoryId,
    string Name,
    string? Description,
    string? Brand,
    Guid? TaxProfileId,
    bool TrackStock,
    SellBy SellBy,
    string Uom,
    bool AllowZeroPrice,
    bool AllowNegativeStock,
    bool NoDiscount,
    Guid? ImageAssetId,
    ItemStatus Status,
    VariantDto Variant,
    IReadOnlyList<ProductOptionDto> Options,
    IReadOnlyList<VariantDto> Variants,
    IReadOnlyList<ModifierGroupDto> ModifierGroups,
    DateTimeOffset UpdatedAt,
    int Version) : IVersioned;
