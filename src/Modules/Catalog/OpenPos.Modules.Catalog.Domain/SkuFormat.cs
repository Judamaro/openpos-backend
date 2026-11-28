// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Generated SKUs: <c>&lt;prefix&gt;-&lt;4-digit sequence&gt;</c>.</summary>
public static class SkuFormat
{
    /// <summary>Prefix used when the product has no category.</summary>
    public const string DefaultPrefix = "GEN";

    /// <summary>Builds a SKU from a prefix and its sequence number.</summary>
    /// <param name="prefix">The category prefix; <see cref="DefaultPrefix"/> when empty.</param>
    /// <param name="sequence">The reserved sequence number.</param>
    /// <returns>The SKU, for example <c>BEB-0042</c>.</returns>
    public static string Format(string prefix, long sequence) =>
        $"{(string.IsNullOrEmpty(prefix) ? DefaultPrefix : prefix)}-{sequence.ToString("D4", CultureInfo.InvariantCulture)}";
}
