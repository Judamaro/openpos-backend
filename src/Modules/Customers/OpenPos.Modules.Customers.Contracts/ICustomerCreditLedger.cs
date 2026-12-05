// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Contracts;

/// <summary>
/// Public API of the credit ledger of the customers (CLI-04). Every call runs in the caller's transaction and takes the row lock of the customer
/// (<c>SELECT ... FOR UPDATE</c>) before it reads the balance, so two sales that charge the same customer at once are serialized and cannot exceed
/// the limit. The calls are idempotent per sale.
/// </summary>
public interface ICustomerCreditLedger
{
    /// <summary>
    /// Charges a sale paid with STORE_CREDIT to the customer (RN-3). Fails with CUSTOMER_REQUIRED (the system customer), CREDIT_NOT_ALLOWED (credit not
    /// enabled, or an anonymized customer) or CREDIT_LIMIT_EXCEEDED (with the available credit in the detail and the <c>available</c> extension).
    /// </summary>
    /// <param name="customerId">The customer of the sale.</param>
    /// <param name="saleId">The sale being completed.</param>
    /// <param name="amount">The sum of the STORE_CREDIT payments of the sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The balance after the charge, or the error that rejects the sale.</returns>
    Task<Result<CreditChargeResult>> ChargeSaleAsync(Guid customerId, Guid saleId, decimal amount, CancellationToken cancellationToken = default);

    /// <summary>Writes the reversal of the charge of a voided sale (RN-4); does nothing when the sale never charged or was already reversed.</summary>
    /// <param name="saleId">The voided sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success.</returns>
    Task<Result> ReverseSaleChargeAsync(Guid saleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Credits what a cancelled layaway had received to the account of the customer (PAG-03 RN-6): a negative <c>ADJUSTMENT</c> tied to the sale, so the
    /// customer owes less (or the store owes the customer). Needs credit enabled; the limit does not apply. Idempotent per sale. Fails with CREDIT_NOT_ALLOWED
    /// (credit not enabled, system or anonymized customer).
    /// </summary>
    /// <param name="customerId">The customer of the layaway.</param>
    /// <param name="saleId">The cancelled layaway sale.</param>
    /// <param name="amount">What was paid, positive.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The balance after the credit, or the error that rejects the cancellation.</returns>
    Task<Result<decimal>> CreditCancelledLayawayAsync(Guid customerId, Guid saleId, decimal amount, CancellationToken cancellationToken = default);

    /// <summary>The balance of the customer right after the charge of a sale (what the receipt shows as "Saldo pendiente").</summary>
    /// <param name="saleId">The sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The balance, or <c>null</c> when the sale did not charge.</returns>
    Task<decimal?> GetBalanceAfterSaleChargeAsync(Guid saleId, CancellationToken cancellationToken = default);
}

/// <summary>The outcome of a charge.</summary>
/// <param name="BalanceAfter">What the customer owes after the charge.</param>
/// <param name="Available">What can still be charged.</param>
public sealed record CreditChargeResult(decimal BalanceAfter, decimal Available);
