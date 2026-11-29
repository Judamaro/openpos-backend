// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Outcome of comparing a count with the expected cash.</summary>
/// <param name="ExpectedCash">The expected cash.</param>
/// <param name="CountedCash">The counted cash.</param>
/// <param name="Difference">Counted minus expected.</param>
/// <param name="Tolerance">The closing tolerance of the session.</param>
public sealed record CashDifference(decimal ExpectedCash, decimal CountedCash, decimal Difference, decimal Tolerance)
{
    /// <summary>Gets whether the difference is beyond the tolerance.</summary>
    public bool OutOfTolerance => CashDifferencePolicy.IsOutOfTolerance(Difference, Tolerance);
}
