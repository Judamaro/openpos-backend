// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>A scale prefix (20 to 29) and how its value digits are read.</summary>
/// <param name="Prefix">The prefix digits.</param>
/// <param name="Kind">Whether the value digits carry a price or a weight.</param>
/// <param name="Decimals">The implied decimals of the value.</param>
public sealed record ScalePrefix(string Prefix, ScaleValueKind Kind, int Decimals);
