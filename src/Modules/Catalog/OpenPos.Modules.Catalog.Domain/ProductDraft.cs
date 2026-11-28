// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>The data needed to create a product.</summary>
/// <param name="Id">A client-supplied id, or null to generate one.</param>
/// <param name="CategoryId">The category, or null for none.</param>
/// <param name="Name">The name, 1 to 200 characters.</param>
/// <param name="Description">The description.</param>
/// <param name="Brand">The brand.</param>
/// <param name="TaxProfileId">The tax profile, or null to inherit.</param>
/// <param name="TrackStock">Whether the stock of the product is tracked.</param>
/// <param name="SellBy">Whether the product is sold by unit or by weight.</param>
/// <param name="Uom">The unit of measure; defaults from <paramref name="SellBy" /> when null.</param>
/// <param name="AllowZeroPrice">Whether a zero price is allowed.</param>
/// <param name="AllowNegativeStock">Whether the stock may go negative.</param>
/// <param name="NoDiscount">Whether discounts are blocked for the product.</param>
/// <param name="ImageAssetId">The image asset, or null for none.</param>
public sealed record ProductDraft(
    Guid? Id,
    Guid? CategoryId,
    string Name,
    string? Description,
    string? Brand,
    Guid? TaxProfileId,
    bool TrackStock,
    SellBy SellBy,
    string? Uom,
    bool AllowZeroPrice,
    bool AllowNegativeStock,
    bool NoDiscount,
    Guid? ImageAssetId);
