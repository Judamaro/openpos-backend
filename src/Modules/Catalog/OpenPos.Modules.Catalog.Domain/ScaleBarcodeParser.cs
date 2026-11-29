// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Pure parser of scale barcodes.</summary>
/// <param name="layout">The layout of the barcodes.</param>
public sealed class ScaleBarcodeParser(ScaleBarcodeLayout layout)
{
    /// <summary>Gets the layout of the barcodes.</summary>
    public ScaleBarcodeLayout Layout { get; } = layout;

    /// <summary>EAN-13 style check digit (weights 3 and 1 from the right, excluding the check digit).</summary>
    /// <param name="code">The complete barcode.</param>
    /// <returns>True when the last digit is the right check digit.</returns>
    public static bool HasValidCheckDigit(string code)
    {
        var sum = 0;
        var weight = 3;
        for (var index = code.Length - 2; index >= 0; index--)
        {
            sum += (code[index] - '0') * weight;
            weight = weight == 3 ? 1 : 3;
        }

        return (10 - (sum % 10)) % 10 == code[^1] - '0';
    }

    /// <summary>Decodes a barcode.</summary>
    /// <param name="code">The scanned code.</param>
    /// <returns>The reading, or null when the code is not a scale barcode of the layout.</returns>
    public ScaleReading? TryParse(string? code)
    {
        if (code is null || code.Length != Layout.TotalLength || !code.All(char.IsAsciiDigit))
        {
            return null;
        }

        var prefix = Layout.Prefixes.FirstOrDefault(candidate => code.StartsWith(candidate.Prefix, StringComparison.Ordinal));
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
}
