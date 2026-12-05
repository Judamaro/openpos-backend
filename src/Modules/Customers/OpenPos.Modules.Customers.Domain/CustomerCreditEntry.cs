// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>
/// An immutable line of the credit ledger of a customer (CLI-04 RN-2). Charges, payments and reversals carry a positive amount and an adjustment its
/// own sign; <see cref="BalanceAfter"/> is the balance once the line applies, written under the row lock of the customer.
/// </summary>
public sealed class CustomerCreditEntry : Entity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private CustomerCreditEntry()
    {
    }

    /// <summary>Gets the position of the line in the ledger of the customer: a store-generated identity, assigned under the row lock of the customer, so its order is the ledger order.</summary>
    public long Seq { get; private set; }

    /// <summary>Gets the customer.</summary>
    public Guid CustomerId { get; private set; }

    /// <summary>Gets the kind of the line.</summary>
    public CreditEntryType Type { get; private set; }

    /// <summary>Gets the amount: positive, except an adjustment that may be negative.</summary>
    public decimal Amount { get; private set; }

    /// <summary>Gets the balance of the account after this line.</summary>
    public decimal BalanceAfter { get; private set; }

    /// <summary>Gets the sale of a charge or of its reversal.</summary>
    public Guid? SaleId { get; private set; }

    /// <summary>Gets the payment method of a payment.</summary>
    public Guid? PaymentMethodId { get; private set; }

    /// <summary>Gets the cash session that received a payment.</summary>
    public Guid? CashSessionId { get; private set; }

    /// <summary>Gets the reference of the payment (voucher or transfer number); never card data.</summary>
    public string? Reference { get; private set; }

    /// <summary>Gets the reason of an adjustment or the note of a payment.</summary>
    public string? Note { get; private set; }

    /// <summary>Builds the charge of a sale.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="saleId">The sale.</param>
    /// <param name="amount">The STORE_CREDIT amount of the sale.</param>
    /// <param name="balanceAfter">The balance after the charge.</param>
    /// <returns>The line.</returns>
    public static CustomerCreditEntry Charge(Guid customerId, Guid saleId, decimal amount, decimal balanceAfter) =>
        new() { Id = Guid.CreateVersion7(), CustomerId = customerId, Type = CreditEntryType.Charge, Amount = amount, BalanceAfter = balanceAfter, SaleId = saleId };

    /// <summary>Builds the reversal of the charge of a voided sale.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="saleId">The voided sale.</param>
    /// <param name="amount">What the sale had charged.</param>
    /// <param name="balanceAfter">The balance after the reversal.</param>
    /// <returns>The line.</returns>
    public static CustomerCreditEntry Reversal(Guid customerId, Guid saleId, decimal amount, decimal balanceAfter) =>
        new() { Id = Guid.CreateVersion7(), CustomerId = customerId, Type = CreditEntryType.Reversal, Amount = amount, BalanceAfter = balanceAfter, SaleId = saleId };

    /// <summary>Builds a payment of the customer.</summary>
    /// <param name="id">The id of the payment (the cash ledger line points at it).</param>
    /// <param name="customerId">The customer.</param>
    /// <param name="amount">The amount paid.</param>
    /// <param name="balanceAfter">The balance after the payment.</param>
    /// <param name="methodId">The payment method.</param>
    /// <param name="cashSessionId">The cash session that received the money.</param>
    /// <param name="reference">The reference, if any.</param>
    /// <param name="note">The note, if any.</param>
    /// <returns>The line.</returns>
    public static CustomerCreditEntry Payment(Guid id, Guid customerId, decimal amount, decimal balanceAfter, Guid methodId, Guid cashSessionId, string? reference, string? note) =>
        new()
        {
            Id = id,
            CustomerId = customerId,
            Type = CreditEntryType.Payment,
            Amount = amount,
            BalanceAfter = balanceAfter,
            PaymentMethodId = methodId,
            CashSessionId = cashSessionId,
            Reference = Clean(reference),
            Note = Clean(note),
        };

    /// <summary>Builds a manual adjustment.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="amount">The signed amount.</param>
    /// <param name="balanceAfter">The balance after the adjustment.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="saleId">The sale the adjustment belongs to (the refund of a cancelled layaway), or null for a manual one.</param>
    /// <returns>The line.</returns>
    public static CustomerCreditEntry Adjustment(Guid customerId, decimal amount, decimal balanceAfter, string reason, Guid? saleId = null) =>
        new() { Id = Guid.CreateVersion7(), CustomerId = customerId, Type = CreditEntryType.Adjustment, Amount = amount, BalanceAfter = balanceAfter, Note = Clean(reason), SaleId = saleId };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
