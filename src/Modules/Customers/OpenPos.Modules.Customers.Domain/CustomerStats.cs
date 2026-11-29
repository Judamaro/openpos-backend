// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>
/// The purchase metrics of a customer (CLI-02 RN-2 and RN-3, table <c>customer_stats</c>): maintained by the consumers of <c>sale.completed</c> and
/// <c>sale.voided</c> with atomic upserts and recomputed from scratch by the verification job. Voided sales are not part of any figure.
/// </summary>
public sealed class CustomerStats
{
    /// <summary>Required by Entity Framework Core.</summary>
    private CustomerStats()
    {
    }

    /// <summary>Gets the customer.</summary>
    public Guid CustomerId { get; private set; }

    /// <summary>Gets the number of completed purchases that were not voided.</summary>
    public int PurchasesCount { get; private set; }

    /// <summary>Gets the sum of the totals of those purchases.</summary>
    public decimal TotalSpent { get; private set; }

    /// <summary>Gets the average ticket: <see cref="TotalSpent"/> divided by <see cref="PurchasesCount"/>.</summary>
    public decimal AvgTicket { get; private set; }

    /// <summary>Gets the instant of the latest purchase that still counts, or null.</summary>
    public DateTimeOffset? LastPurchaseAt { get; private set; }

    /// <summary>Gets the currency of the amounts, if any purchase was recorded.</summary>
    public string? Currency { get; private set; }

    /// <summary>Gets when the row was last changed.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The average ticket for a count and a total (zero without purchases).</summary>
    /// <param name="purchases">The number of purchases.</param>
    /// <param name="totalSpent">The total spent.</param>
    /// <returns>The average, rounded to four decimals.</returns>
    public static decimal AverageTicket(int purchases, decimal totalSpent) =>
        purchases <= 0 ? 0m : decimal.Round(totalSpent / purchases, 4, MidpointRounding.AwayFromZero);
}
