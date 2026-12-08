// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Abstractions;

/// <summary>A customer of the list with their credit data.</summary>
/// <param name="Id">The customer.</param>
/// <param name="FullName">The name.</param>
/// <param name="DocumentType">The document type.</param>
/// <param name="DocumentNumber">The document number.</param>
/// <param name="PhoneE164">The phone.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="CreditEnabled">Whether credit is enabled.</param>
/// <param name="CreditLimit">The credit limit.</param>
/// <param name="Balance">What the customer owes.</param>
public sealed record CustomerBalanceRow(
    Guid Id,
    string FullName,
    string? DocumentType,
    string? DocumentNumber,
    string? PhoneE164,
    string? Email,
    bool CreditEnabled,
    decimal CreditLimit,
    decimal Balance);

/// <summary>The filter and the keyset position of the customer list.</summary>
/// <param name="Terms">The search terms (see <c>CustomerSearchText.QueryTerms</c>); empty for no search.</param>
/// <param name="WithBalance">Only customers that owe something.</param>
/// <param name="AfterName">The full name of the last customer of the previous page.</param>
/// <param name="AfterId">The id of the last customer of the previous page.</param>
/// <param name="Limit">How many customers to return.</param>
public sealed record CustomerListCriteria(IReadOnlyList<string> Terms, bool WithBalance, string? AfterName, Guid? AfterId, int Limit);

/// <summary>Persistence port of the credit ledger of the customers (CLI-04).</summary>
public interface ICustomerCreditRepository
{
    /// <summary>
    /// Locks the row of the customer (<c>FOR UPDATE</c>, until the transaction ends) and then reads the balance from the ledger, so a concurrent writer
    /// waits and the balance already includes what it committed.
    /// </summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or <c>null</c> when the customer does not exist.</returns>
    Task<CreditAccount?> LockAccountAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>Reads the account without locking it.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or <c>null</c> when the customer does not exist.</returns>
    Task<CreditAccount?> GetAccountAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>Starts tracking a ledger line; <see cref="ICustomersUnitOfWork.SaveChangesAsync"/> writes it.</summary>
    /// <param name="entry">The line.</param>
    void Add(CustomerCreditEntry entry);

    /// <summary>The charge or the reversal of a sale.</summary>
    /// <param name="saleId">The sale.</param>
    /// <param name="type">CHARGE or REVERSAL.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The line, or <c>null</c>.</returns>
    Task<CustomerCreditEntry?> FindBySaleAsync(Guid saleId, CreditEntryType type, CancellationToken cancellationToken);

    /// <summary>A payment of the customer.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="paymentId">The payment (ledger line).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The line, or <c>null</c> when it is not a payment of the customer.</returns>
    Task<CustomerCreditEntry?> GetPaymentAsync(Guid customerId, Guid paymentId, CancellationToken cancellationToken);

    /// <summary>The lines of the ledger, newest first, after the line with the given seq.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="afterSeq">The seq of the last line of the previous page, or <c>null</c>.</param>
    /// <param name="limit">How many lines.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lines.</returns>
    Task<IReadOnlyList<CustomerCreditEntry>> ListEntriesAsync(Guid customerId, long? afterSeq, int limit, CancellationToken cancellationToken);

    /// <summary>The balance of the customer as it was before a payment: the <c>balance_after</c> of the line plus what it paid.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The balance, or zero when there are no lines.</returns>
    Task<decimal> GetBalanceAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>Whether the customer has any store-credit ledger line (a charge, a payment, an adjustment or a reversal), even one that nets to zero.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the ledger has at least one line.</returns>
    Task<bool> HasEntriesAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>The active customers (not the system one) that match the filter, by name, with their credit data.</summary>
    /// <param name="criteria">The filter and the position.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>At most <see cref="CustomerListCriteria.Limit"/> customers.</returns>
    Task<IReadOnlyList<CustomerBalanceRow>> ListCustomersAsync(CustomerListCriteria criteria, CancellationToken cancellationToken);
}
