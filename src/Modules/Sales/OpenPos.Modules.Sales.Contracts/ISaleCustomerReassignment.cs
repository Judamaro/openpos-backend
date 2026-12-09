// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>Implemented by Sales: moves the sales of a customer to another one when two customers are merged (OFF-03 RN-4). It runs in the caller's transaction.</summary>
public interface ISaleCustomerReassignment
{
    /// <summary>
    /// Locks the sale rows of a customer (<c>FOR UPDATE</c>, by id). A merge calls it before it locks the customer rows: every path that completes, pays or
    /// voids a sale locks the sale before its customer, so taking them in the same order keeps the merge from deadlocking with them.
    /// </summary>
    /// <param name="customerId">The customer whose sales will be moved.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task LockSalesAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>Gives every sale (and coupon redemption) of <paramref name="fromCustomerId"/> to <paramref name="toCustomerId"/>.</summary>
    /// <param name="fromCustomerId">The customer that loses its sales (the duplicate).</param>
    /// <param name="toCustomerId">The customer that receives them.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many sales were reassigned.</returns>
    Task<int> ReassignAsync(Guid fromCustomerId, Guid toCustomerId, CancellationToken cancellationToken = default);
}
