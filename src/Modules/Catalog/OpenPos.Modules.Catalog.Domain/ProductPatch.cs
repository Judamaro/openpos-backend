// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Partial update of a product. Unset fields stay as they are.</summary>
/// <param name="Name">The new name, or null to keep it.</param>
/// <param name="Description">The new description.</param>
/// <param name="Brand">The new brand.</param>
/// <param name="CategoryId">The new category.</param>
/// <param name="TaxProfileId">The new tax profile.</param>
/// <param name="TrackStock">The new stock tracking flag, or null to keep it.</param>
/// <param name="SellBy">The new sell-by mode, or null to keep it.</param>
/// <param name="Uom">The new unit of measure, or null to keep it.</param>
/// <param name="AllowZeroPrice">The new zero-price flag, or null to keep it.</param>
/// <param name="AllowNegativeStock">The new negative-stock flag, or null to keep it.</param>
/// <param name="NoDiscount">The new no-discount flag, or null to keep it.</param>
/// <param name="ImageAssetId">The new image asset.</param>
public sealed record ProductPatch(
    string? Name = null,
    Patchable<string?> Description = default,
    Patchable<string?> Brand = default,
    Patchable<Guid?> CategoryId = default,
    Patchable<Guid?> TaxProfileId = default,
    bool? TrackStock = null,
    SellBy? SellBy = null,
    string? Uom = null,
    bool? AllowZeroPrice = null,
    bool? AllowNegativeStock = null,
    bool? NoDiscount = null,
    Patchable<Guid?> ImageAssetId = default);
