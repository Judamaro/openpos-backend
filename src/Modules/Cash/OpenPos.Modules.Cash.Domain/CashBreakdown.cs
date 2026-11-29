// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Cash counted by denomination: how many bills or coins of each value (CAJ-01 RN-2, CAJ-02 RN-2).</summary>
public sealed record CashBreakdown
{
    private CashBreakdown(IReadOnlyDictionary<decimal, int> counts) => Counts = counts;

    /// <summary>Gets the denomination value to number of pieces (never zero or negative).</summary>
    public IReadOnlyDictionary<decimal, int> Counts { get; }

    /// <summary>Gets the sum of every denomination times its number of pieces.</summary>
    public decimal Total => Counts.Sum(count => count.Key * count.Value);

    /// <summary>Builds a breakdown from its lines: repeated denominations are added and zero counts dropped.</summary>
    /// <param name="lines">The denomination values and their number of pieces.</param>
    /// <returns>The breakdown, or a validation error for an invalid denomination or count.</returns>
    public static Result<CashBreakdown> Create(IEnumerable<(decimal Value, int Count)> lines)
    {
        var counts = new SortedDictionary<decimal, int>(Comparer<decimal>.Create((first, second) => second.CompareTo(first)));
        foreach (var (value, count) in lines)
        {
            if (value <= 0 || decimal.Round(value, 4) != value)
            {
                return CashSessionErrors.InvalidDenomination();
            }

            if (count < 0)
            {
                return CashSessionErrors.InvalidQuantity();
            }

            if (count == 0)
            {
                continue;
            }

            counts[value] = counts.TryGetValue(value, out var existing) ? existing + count : count;
        }

        return new CashBreakdown(counts);
    }

    /// <summary>The declared total must equal the sum of the breakdown (BREAKDOWN_MISMATCH).</summary>
    /// <param name="declaredTotal">The total the cashier declared.</param>
    /// <returns>Success, or BREAKDOWN_MISMATCH.</returns>
    public Result VerifyTotal(decimal declaredTotal) =>
        Total == declaredTotal
            ? Result.Success()
            : CashSessionErrors.BreakdownMismatch(Total, declaredTotal);
}
