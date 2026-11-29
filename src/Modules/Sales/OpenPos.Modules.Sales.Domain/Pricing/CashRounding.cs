// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Pricing;

/// <summary>
/// Cash rounding (POS-04 step 8). It does not belong to the totals engine: it applies when a cash payment is taken, is stored apart
/// (<c>sales.rounding_adjustment</c>) and never changes the taxes.
/// </summary>
public static class CashRounding
{
    /// <summary><c>round(total, increment) - total</c>; zero when no increment is configured.</summary>
    public static decimal Adjustment(decimal total, decimal? increment, RoundingMode mode) =>
        increment is not > 0m ? 0m : Rounding.RoundToIncrement(total, increment.Value, mode) - total;

    /// <summary>What the customer owes in cash: the total plus the adjustment.</summary>
    public static decimal Payable(decimal total, decimal? increment, RoundingMode mode) => total + Adjustment(total, increment, mode);
}
