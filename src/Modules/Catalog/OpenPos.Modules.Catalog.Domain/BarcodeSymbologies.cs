// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Maps the wire names of barcode symbologies (EAN13, EAN8, UPCA, CODE128, INTERNAL).</summary>
public static class BarcodeSymbologies
{
    /// <summary>Gets the wire name of a symbology.</summary>
    /// <param name="symbology">The symbology.</param>
    /// <returns>The wire name; INTERNAL for any symbology without a specific name.</returns>
    public static string ToWire(BarcodeSymbology symbology) => symbology switch
    {
        BarcodeSymbology.Ean13 => "EAN13",
        BarcodeSymbology.Ean8 => "EAN8",
        BarcodeSymbology.UpcA => "UPCA",
        BarcodeSymbology.Code128 => "CODE128",
        _ => "INTERNAL",
    };

    /// <summary>Parses a wire name (case-insensitive, underscores ignored).</summary>
    /// <param name="wire">The wire name.</param>
    /// <param name="symbology">The parsed symbology when the method returns true.</param>
    /// <returns>True when the name is known.</returns>
    public static bool TryParse(string? wire, out BarcodeSymbology symbology)
    {
        switch (wire?.Trim().ToUpperInvariant().Replace("_", string.Empty, StringComparison.Ordinal))
        {
            case "EAN13": symbology = BarcodeSymbology.Ean13; return true;
            case "EAN8": symbology = BarcodeSymbology.Ean8; return true;
            case "UPCA": symbology = BarcodeSymbology.UpcA; return true;
            case "CODE128": symbology = BarcodeSymbology.Code128; return true;
            case "INTERNAL": symbology = BarcodeSymbology.Internal; return true;
            default: symbology = default; return false;
        }
    }
}
