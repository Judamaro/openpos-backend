// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Contracts;

/// <summary>What <see cref="ICustomerDirectory.LockForSaleAsync"/> found.</summary>
public enum CustomerLockStatus
{
    /// <summary>The customer does not exist.</summary>
    Missing,

    /// <summary>The customer exists and can take a sale.</summary>
    Active,

    /// <summary>The customer was merged into another one: the sale belongs to the survivor.</summary>
    Archived,
}

/// <summary>Public API of Customers. Joins the caller's transaction.</summary>
public interface ICustomerDirectory
{
    /// <summary>Looks one customer up.</summary>
    /// <param name="customerId">The customer id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The customer, or <c>null</c> when it does not exist.</returns>
    Task<CustomerSummary?> GetAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a <c>FOR UPDATE</c> row lock on the customer until the end of the caller's transaction, so a merge of that customer waits for the sale being written,
    /// or the sale learns that the customer was archived. It is the lock that earning points and charging store credit take anyway, so it is not upgraded later
    /// (two sales of one customer holding a weaker lock would deadlock on the upgrade). A sale takes the locks in the order customer, coupon, stock.
    /// </summary>
    /// <param name="customerId">The customer id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the customer is missing, active or archived (merged into another one).</returns>
    Task<CustomerLockStatus> LockForSaleAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>The customers that exist among <paramref name="customerIds"/>.</summary>
    /// <param name="customerIds">The ids to look up.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The existing customers by id.</returns>
    Task<IReadOnlyDictionary<Guid, CustomerSummary>> GetManyAsync(IEnumerable<Guid> customerIds, CancellationToken cancellationToken = default);
}
