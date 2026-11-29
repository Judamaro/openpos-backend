// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>One row of <c>payments_void_facts</c>: the payments refunded by a void, keyed like <see cref="SalesVoidFact"/> (sale day and void day).</summary>
public sealed class PaymentVoidFact
{
    /// <summary>Gets or sets the day of the sale.</summary>
    public DateOnly SaleDate { get; set; }

    /// <summary>Gets or sets the day of the void.</summary>
    public DateOnly VoidDate { get; set; }

    /// <summary>Gets or sets the branch.</summary>
    public Guid BranchId { get; set; }

    /// <summary>Gets or sets the register.</summary>
    public Guid RegisterId { get; set; }

    /// <summary>Gets or sets the cashier of the sale.</summary>
    public Guid CashierId { get; set; }

    /// <summary>Gets or sets the payment method.</summary>
    public Guid MethodId { get; set; }

    /// <summary>Gets or sets the method name.</summary>
    public string MethodName { get; set; } = string.Empty;

    /// <summary>Gets or sets the amount refunded.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the number of payments refunded.</summary>
    public int Count { get; set; }

    /// <summary>Builds the void row of a payment row.</summary>
    /// <param name="payment">The row of the completed sale.</param>
    /// <param name="voidDate">The day of the void.</param>
    /// <returns>The void row.</returns>
    public static PaymentVoidFact From(PaymentDailyFact payment, DateOnly voidDate) => new()
    {
        SaleDate = payment.Date,
        VoidDate = voidDate,
        BranchId = payment.BranchId,
        RegisterId = payment.RegisterId,
        CashierId = payment.CashierId,
        MethodId = payment.MethodId,
        MethodName = payment.MethodName,
        Amount = payment.Amount,
        Count = payment.Count,
    };

    /// <summary>The identity of the row (the primary key).</summary>
    /// <returns>A string that is equal for rows of the same key.</returns>
    public string Key() => $"{SaleDate:yyyy-MM-dd}|{VoidDate:yyyy-MM-dd}|{BranchId}|{RegisterId}|{CashierId}|{MethodId}";

    /// <summary>Tells whether the figures equal those of another row.</summary>
    /// <param name="other">The other row.</param>
    /// <returns>True when amount and count are equal.</returns>
    public bool SameFigures(PaymentVoidFact other) => Amount == other.Amount && Count == other.Count;

    /// <summary>Adds the figures of another row (same key) to this one.</summary>
    /// <param name="other">The row to add.</param>
    public void Add(PaymentVoidFact other)
    {
        Amount += other.Amount;
        Count += other.Count;
    }
}
