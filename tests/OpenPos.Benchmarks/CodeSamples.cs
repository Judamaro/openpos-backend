// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Benchmarks;

/// <summary>The barcodes and SKUs the seed generates for variant number <c>n</c>.</summary>
internal static class CodeSamples
{
    /// <summary>The barcode of variant <paramref name="n"/>.</summary>
    /// <param name="n">The variant number (1 to the catalog size).</param>
    /// <returns>A 13-digit code.</returns>
    public static string Barcode(int n) => "7702" + n.ToString("D9", CultureInfo.InvariantCulture);

    /// <summary>The SKU of variant <paramref name="n"/>.</summary>
    /// <param name="n">The variant number (1 to the catalog size).</param>
    /// <returns>The SKU.</returns>
    public static string Sku(int n) => "SKU-" + n.ToString("D6", CultureInfo.InvariantCulture);
}
