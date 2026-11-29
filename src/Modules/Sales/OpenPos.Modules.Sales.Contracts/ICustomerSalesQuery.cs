// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>
/// Implemented by Sales over its tables (Dapper, keyset pagination on <c>sales(customer_id, completed_at DESC)</c>). Customers reads a customer's
/// purchase history through it and never touches the sales tables (CLI-02).
/// </summary>
public interface ICustomerSalesQuery
{
    /// <summary>Lists the COMPLETED, VOIDED (marked) and PARTIALLY_PAID (reserved) sales of a customer, newest first.</summary>
    /// <param name="criteria">The criteria.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page, or a validation failure for a malformed cursor.</returns>
    Task<Result<CustomerSalesPage>> ListAsync(CustomerSalesCriteria criteria, CancellationToken cancellationToken = default);

    /// <summary>The <c>completed_at</c> of the latest sale of the customer that is still COMPLETED, or null.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The instant, or null.</returns>
    Task<DateTimeOffset?> GetLastPurchaseAtAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>Streams every COMPLETED sale of customers other than Consumidor final (the input of the stats verification).</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The purchases.</returns>
    IAsyncEnumerable<CustomerPurchase> StreamPurchasesAsync(CancellationToken cancellationToken = default);
}
