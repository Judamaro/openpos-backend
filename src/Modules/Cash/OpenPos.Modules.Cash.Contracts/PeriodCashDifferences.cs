// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>Cash differences of the sessions closed in a period.</summary>
/// <param name="Sessions">Closed sessions.</param>
/// <param name="SurplusTotal">Sum of the positive differences.</param>
/// <param name="ShortageTotal">Sum of the negative differences (a negative number).</param>
/// <param name="Net">Surpluses plus shortages.</param>
/// <param name="OutOfToleranceSessions">Sessions whose difference exceeded the tolerance.</param>
public sealed record PeriodCashDifferences(int Sessions, decimal SurplusTotal, decimal ShortageTotal, decimal Net, int OutOfToleranceSessions)
{
    /// <summary>Gets a period without sessions.</summary>
    public static PeriodCashDifferences None { get; } = new(0, 0m, 0m, 0m, 0);
}
