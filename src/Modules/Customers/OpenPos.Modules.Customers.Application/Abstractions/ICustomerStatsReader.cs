// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Abstractions;

/// <summary>Read side of <c>customer_stats</c> and <c>customer_product_stats</c>.</summary>
public interface ICustomerStatsReader
{
    /// <summary>The metrics of a customer, or null when nothing was recorded yet.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The metrics with the top products.</returns>
    Task<CustomerStatsView?> GetAsync(Guid customerId, CancellationToken cancellationToken);
}
