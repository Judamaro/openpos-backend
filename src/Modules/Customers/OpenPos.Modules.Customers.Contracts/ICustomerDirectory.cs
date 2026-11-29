// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Contracts;

/// <summary>Public API of Customers. Joins the caller's transaction.</summary>
public interface ICustomerDirectory
{
    /// <summary>Looks one customer up.</summary>
    /// <param name="customerId">The customer id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The customer, or <c>null</c> when it does not exist.</returns>
    Task<CustomerSummary?> GetAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>The customers that exist among <paramref name="customerIds"/>.</summary>
    /// <param name="customerIds">The ids to look up.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The existing customers by id.</returns>
    Task<IReadOnlyDictionary<Guid, CustomerSummary>> GetManyAsync(IEnumerable<Guid> customerIds, CancellationToken cancellationToken = default);
}
