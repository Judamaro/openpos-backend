// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Abstractions;

/// <summary>Persistence port of the loyalty ledger and the loyalty settings of the customers (CLI-03).</summary>
public interface ILoyaltyRepository
{
    /// <summary>Locks the row of the customer (<c>FOR UPDATE</c>, until the transaction ends) and then reads the balance of points, so a concurrent writer waits.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or <c>null</c> when the customer does not exist.</returns>
    Task<LoyaltyAccount?> LockAccountAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>Reads the account without locking it.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, or <c>null</c> when the customer does not exist.</returns>
    Task<LoyaltyAccount?> GetAccountAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>Whether the customer has any line in the loyalty ledger, whatever its balance.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when at least one line exists.</returns>
    Task<bool> HasEntriesAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>Starts tracking a ledger line; <see cref="ICustomersUnitOfWork.SaveChangesAsync"/> writes it.</summary>
    /// <param name="entry">The line.</param>
    void Add(CustomerLoyaltyEntry entry);

    /// <summary>The line of a kind written for a sale.</summary>
    /// <param name="saleId">The sale.</param>
    /// <param name="type">The kind.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The line, or <c>null</c>.</returns>
    Task<CustomerLoyaltyEntry?> FindBySaleAsync(Guid saleId, LoyaltyEntryType type, CancellationToken cancellationToken);

    /// <summary>The lines of the ledger, newest first, after the line with the given seq.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="afterSeq">The seq of the last line of the previous page, or <c>null</c>.</param>
    /// <param name="limit">How many lines.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lines.</returns>
    Task<IReadOnlyList<CustomerLoyaltyEntry>> ListEntriesAsync(Guid customerId, long? afterSeq, int limit, CancellationToken cancellationToken);

    /// <summary>The settings (untracked) and whether the row exists; the defaults when it does not.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The settings and whether they were stored.</returns>
    Task<(LoyaltySettings Settings, bool Stored)> GetSettingsAsync(CancellationToken cancellationToken);

    /// <summary>The settings row, tracked, created with the defaults when it does not exist.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The row.</returns>
    Task<LoyaltySettings> GetSettingsForUpdateAsync(CancellationToken cancellationToken);
}
