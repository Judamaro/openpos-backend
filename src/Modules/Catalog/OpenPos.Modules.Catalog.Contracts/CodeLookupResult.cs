// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>A variant found by code, with the quantity or price embedded in a scale barcode (CAT-01 RN-6).</summary>
/// <param name="Variant">The variant.</param>
/// <param name="MatchedBy">How the code was resolved.</param>
/// <param name="EmbeddedQuantity">The weight embedded in a scale barcode, or null.</param>
/// <param name="EmbeddedPrice">The price embedded in a scale barcode, or null.</param>
public sealed record CodeLookupResult(SellableVariant Variant, CodeMatch MatchedBy, decimal? EmbeddedQuantity, decimal? EmbeddedPrice);
