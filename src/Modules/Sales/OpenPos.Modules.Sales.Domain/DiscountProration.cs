// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>
/// Pure proration of an amount over weights (POS-05 RN-4/RN-5): each share is the proportional part rounded to the minor unit of the currency and
/// the rounding residue goes to the largest weight (the first one on ties), so the shares always add up to the amount.
/// </summary>
public static class DiscountProration
{
    /// <summary>Distributes <paramref name="total"/> over <paramref name="weights"/>.</summary>
    /// <param name="total">The amount to distribute (not negative).</param>
    /// <param name="weights">The weights (not negative), e.g. quantities or net amounts.</param>
    /// <param name="minorUnits">The decimals of the currency.</param>
    /// <param name="mode">The rounding mode.</param>
    /// <returns>One share per weight, in the same order; all zero when the weights add up to zero.</returns>
    public static decimal[] Prorate(decimal total, IReadOnlyList<decimal> weights, int minorUnits, RoundingMode mode)
    {
        var shares = new decimal[weights.Count];
        var weight = weights.Sum();
        if (total <= 0 || weight <= 0)
        {
            return shares;
        }

        var distributed = 0m;
        for (var i = 0; i < shares.Length; i++)
        {
            shares[i] = Rounding.Round(total * weights[i] / weight, minorUnits, mode);
            distributed += shares[i];
        }

        var residue = total - distributed;
        if (residue == 0)
        {
            return shares;
        }

        // A positive residue goes whole to the largest weight. A negative one comes off the largest weight and spills to the next largest only
        // when its share cannot cover it (a share never goes negative).
        var remaining = Math.Abs(residue);
        foreach (var index in Enumerable.Range(0, shares.Length).OrderByDescending(candidate => weights[candidate]).ThenBy(candidate => candidate))
        {
            var take = residue > 0 ? remaining : Math.Min(remaining, shares[index]);
            shares[index] += residue > 0 ? take : -take;
            remaining -= take;
            if (remaining == 0)
            {
                break;
            }
        }

        return shares;
    }
}
