// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>One row of <c>payments_daily_facts</c> (REP-01 RN-3): what was collected with a payment method on a business day, net of change.</summary>
public sealed class PaymentDailyFact
{
    /// <summary>Gets or sets the day in the business time zone.</summary>
    public DateOnly Date { get; set; }

    /// <summary>Gets or sets the branch.</summary>
    public Guid BranchId { get; set; }

    /// <summary>Gets or sets the register.</summary>
    public Guid RegisterId { get; set; }

    /// <summary>Gets or sets the cashier.</summary>
    public Guid CashierId { get; set; }

    /// <summary>Gets or sets the payment method.</summary>
    public Guid MethodId { get; set; }

    /// <summary>Gets or sets the name of the method when it was used.</summary>
    public string MethodName { get; set; } = string.Empty;

    /// <summary>Gets or sets the amount collected.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the number of payments.</summary>
    public int Count { get; set; }

    /// <summary>The identity of the row (the primary key).</summary>
    /// <returns>A string that is equal for rows of the same key.</returns>
    public string Key() => $"{Date:yyyy-MM-dd}|{BranchId}|{RegisterId}|{CashierId}|{MethodId}";

    /// <summary>Tells whether the figures equal those of another row.</summary>
    /// <param name="other">The other row.</param>
    /// <returns>True when amount and count are equal.</returns>
    public bool SameFigures(PaymentDailyFact other) => Amount == other.Amount && Count == other.Count;

    /// <summary>Adds the figures of another row (same key) to this one.</summary>
    /// <param name="other">The row to add.</param>
    public void Add(PaymentDailyFact other)
    {
        Amount += other.Amount;
        Count += other.Count;
    }
}
