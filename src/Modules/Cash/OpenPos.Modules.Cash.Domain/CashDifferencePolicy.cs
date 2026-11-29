// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Closing difference arithmetic (CAJ-02 RN-4).</summary>
public static class CashDifferencePolicy
{
    /// <summary>The difference of a count: counted minus expected.</summary>
    /// <param name="counted">The counted cash.</param>
    /// <param name="expected">The expected cash.</param>
    /// <returns>Negative for a shortage, positive for a surplus.</returns>
    public static decimal Difference(decimal counted, decimal expected) => counted - expected;

    /// <summary>True when the absolute difference is strictly above the tolerance: a note and an approval are then required.</summary>
    /// <param name="difference">The difference.</param>
    /// <param name="tolerance">The closing tolerance.</param>
    /// <returns><c>true</c> when the difference is beyond the tolerance.</returns>
    public static bool IsOutOfTolerance(decimal difference, decimal tolerance) => Math.Abs(difference) > tolerance;
}
