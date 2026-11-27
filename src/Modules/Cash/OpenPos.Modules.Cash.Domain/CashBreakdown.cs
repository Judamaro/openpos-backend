// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Cash counted by denomination: how many bills or coins of each value (CAJ-01 RN-2, CAJ-02 RN-2).</summary>
public sealed record CashBreakdown
{
    private CashBreakdown(IReadOnlyDictionary<decimal, int> counts) => Counts = counts;

    /// <summary>Denomination value to number of pieces (never zero or negative).</summary>
    public IReadOnlyDictionary<decimal, int> Counts { get; }

    public decimal Total => Counts.Sum(c => c.Key * c.Value);

    public static Result<CashBreakdown> Create(IEnumerable<(decimal Value, int Count)> lines)
    {
        var counts = new SortedDictionary<decimal, int>(Comparer<decimal>.Create((a, b) => b.CompareTo(a)));
        foreach (var (value, count) in lines)
        {
            if (value <= 0 || decimal.Round(value, 4) != value)
            {
                return Error.Validation("breakdown", "denominations must be greater than zero", "invalid_denomination");
            }

            if (count < 0)
            {
                return Error.Validation("breakdown", "counts must not be negative", "invalid_quantity");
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
    public Result VerifyTotal(decimal declaredTotal) =>
        Total == declaredTotal
            ? Result.Success()
            : Error.From(ErrorCodes.BreakdownMismatch, detail: $"The breakdown adds up to {Total:0.####} but {declaredTotal:0.####} was declared");
}
