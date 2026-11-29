// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>A decoded scale barcode. <see cref="ItemKey"/> (prefix + item code) is what identifies the product: it is stored as a barcode of the variant.</summary>
/// <param name="Prefix">The prefix digits.</param>
/// <param name="ItemCode">The item code digits.</param>
/// <param name="Kind">Whether the value is a price or a weight.</param>
/// <param name="Value">The decoded value, with the implied decimals applied.</param>
public sealed record ScaleReading(string Prefix, string ItemCode, ScaleValueKind Kind, decimal Value)
{
    /// <summary>Gets the key that identifies the product (prefix plus item code).</summary>
    public string ItemKey => Prefix + ItemCode;

    /// <summary>Gets the embedded price, or null when the barcode carries a weight.</summary>
    public decimal? EmbeddedPrice => Kind == ScaleValueKind.Price ? Value : null;

    /// <summary>Gets the embedded weight, or null when the barcode carries a price.</summary>
    public decimal? EmbeddedQuantity => Kind == ScaleValueKind.Weight ? Value : null;
}
