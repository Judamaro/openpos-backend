// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>
/// Layout of scale barcodes (CAT-01 RN-6): <c>PP IIIII VVVVV C</c>. <c>PP</c> is a configurable prefix, <c>IIIII</c> the item code,
/// <c>VVVVV</c> the embedded price or weight with <c>Decimals</c> implied decimals and <c>C</c> the EAN-13 check digit.
/// </summary>
/// <param name="Prefixes">The accepted prefixes.</param>
/// <param name="PrefixLength">The length of the prefix.</param>
/// <param name="ItemLength">The length of the item code.</param>
/// <param name="ValueLength">The length of the value digits.</param>
/// <param name="ValidateCheckDigit">Whether the check digit is verified.</param>
public sealed record ScaleBarcodeLayout(IReadOnlyList<ScalePrefix> Prefixes, int PrefixLength = 2, int ItemLength = 5, int ValueLength = 5, bool ValidateCheckDigit = true)
{
    /// <summary>Gets the default layout: prefixes 20 to 24 carry a price (whole currency units), 25 to 29 carry a weight in grams (3 decimals).</summary>
    public static ScaleBarcodeLayout Default { get; } = new(
        [.. Enumerable.Range(20, 5).Select(prefix => new ScalePrefix(prefix.ToString(CultureInfo.InvariantCulture), ScaleValueKind.Price, 0)),
         .. Enumerable.Range(25, 5).Select(prefix => new ScalePrefix(prefix.ToString(CultureInfo.InvariantCulture), ScaleValueKind.Weight, 3))]);

    /// <summary>Gets the total length of a barcode: prefix, item code, value and check digit.</summary>
    public int TotalLength => PrefixLength + ItemLength + ValueLength + 1;
}
