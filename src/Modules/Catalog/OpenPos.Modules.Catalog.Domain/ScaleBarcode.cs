// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>What the value digits of a scale barcode carry.</summary>
public enum ScaleValueKind
{
    Price,
    Weight,
}

/// <summary>A scale prefix (20 to 29) and how its value digits are read.</summary>
public sealed record ScalePrefix(string Prefix, ScaleValueKind Kind, int Decimals);

/// <summary>
/// Layout of scale barcodes (CAT-01 RN-6): <c>PP IIIII VVVVV C</c>. <c>PP</c> is a configurable prefix, <c>IIIII</c> the item code,
/// <c>VVVVV</c> the embedded price or weight with <c>Decimals</c> implied decimals and <c>C</c> the EAN-13 check digit.
/// </summary>
public sealed record ScaleBarcodeLayout(IReadOnlyList<ScalePrefix> Prefixes, int PrefixLength = 2, int ItemLength = 5, int ValueLength = 5, bool ValidateCheckDigit = true)
{
    public int TotalLength => PrefixLength + ItemLength + ValueLength + 1;

    /// <summary>The default: prefixes 20 to 24 carry a price (whole currency units), 25 to 29 carry a weight in grams (3 decimals).</summary>
    public static ScaleBarcodeLayout Default { get; } = new(
        [.. Enumerable.Range(20, 5).Select(p => new ScalePrefix(p.ToString(CultureInfo.InvariantCulture), ScaleValueKind.Price, 0)),
         .. Enumerable.Range(25, 5).Select(p => new ScalePrefix(p.ToString(CultureInfo.InvariantCulture), ScaleValueKind.Weight, 3))]);
}

/// <summary>A decoded scale barcode. <see cref="ItemKey"/> (prefix + item code) is what identifies the product: it is stored as a barcode of the variant.</summary>
public sealed record ScaleReading(string Prefix, string ItemCode, ScaleValueKind Kind, decimal Value)
{
    public string ItemKey => Prefix + ItemCode;

    public decimal? EmbeddedPrice => Kind == ScaleValueKind.Price ? Value : null;

    public decimal? EmbeddedQuantity => Kind == ScaleValueKind.Weight ? Value : null;
}

/// <summary>Pure parser of scale barcodes.</summary>
public sealed class ScaleBarcodeParser(ScaleBarcodeLayout layout)
{
    public ScaleBarcodeLayout Layout { get; } = layout;

    public ScaleReading? TryParse(string? code)
    {
        if (code is null || code.Length != Layout.TotalLength || !code.All(char.IsAsciiDigit))
        {
            return null;
        }

        var prefix = Layout.Prefixes.FirstOrDefault(p => code.StartsWith(p.Prefix, StringComparison.Ordinal));
        if (prefix is null)
        {
            return null;
        }

        if (Layout.ValidateCheckDigit && !HasValidCheckDigit(code))
        {
            return null;
        }

        var item = code.Substring(Layout.PrefixLength, Layout.ItemLength);
        var raw = long.Parse(code.AsSpan(Layout.PrefixLength + Layout.ItemLength, Layout.ValueLength), CultureInfo.InvariantCulture);
        var value = raw / (decimal)Math.Pow(10, prefix.Decimals);
        return new ScaleReading(prefix.Prefix, item, prefix.Kind, value);
    }

    /// <summary>EAN-13 style check digit (weights 3 and 1 from the right, excluding the check digit).</summary>
    public static bool HasValidCheckDigit(string code)
    {
        var sum = 0;
        var weight = 3;
        for (var i = code.Length - 2; i >= 0; i--)
        {
            sum += (code[i] - '0') * weight;
            weight = weight == 3 ? 1 : 3;
        }

        return (10 - (sum % 10)) % 10 == code[^1] - '0';
    }
}
