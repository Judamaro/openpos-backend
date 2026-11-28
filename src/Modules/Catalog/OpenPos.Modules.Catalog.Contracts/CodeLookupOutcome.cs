// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>Outcome of a code lookup: a match, nothing, or an ambiguity (a barcode of one variant equals the SKU of another).</summary>
/// <param name="Match">The match, or null.</param>
/// <param name="CodeAmbiguous">Whether the code is ambiguous.</param>
public sealed record CodeLookupOutcome(CodeLookupResult? Match, bool CodeAmbiguous)
{
    /// <summary>Gets the outcome of a code that matches nothing.</summary>
    public static CodeLookupOutcome NotFound { get; } = new(null, false);

    /// <summary>Gets the outcome of an ambiguous code.</summary>
    public static CodeLookupOutcome Ambiguous { get; } = new(null, true);

    /// <summary>Creates the outcome of a match.</summary>
    /// <param name="match">The match.</param>
    /// <returns>The outcome.</returns>
    public static CodeLookupOutcome Found(CodeLookupResult match) => new(match, false);
}
