// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="ISaleCustomerReassignment"/>: one statement per table, in the caller's transaction.</summary>
/// <param name="session">The database session (shares the transaction of the caller).</param>
internal sealed class SaleCustomerReassignment(IDbSession session) : ISaleCustomerReassignment
{
    /// <inheritdoc />
    public async Task LockSalesAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        await session.QueryAsync<Guid>("SELECT id FROM sales.sales WHERE customer_id = @customerId ORDER BY id FOR UPDATE", new { customerId }, cancellationToken);

    /// <inheritdoc />
    public async Task<int> ReassignAsync(Guid fromCustomerId, Guid toCustomerId, CancellationToken cancellationToken = default)
    {
        var moved = await session.ExecuteAsync(
            "UPDATE sales.sales SET customer_id = @toCustomerId, updated_at = now(), version = version + 1 WHERE customer_id = @fromCustomerId",
            new { fromCustomerId, toCustomerId },
            cancellationToken);
        await session.ExecuteAsync(
            "UPDATE sales.coupon_redemptions SET customer_id = @toCustomerId WHERE customer_id = @fromCustomerId",
            new { fromCustomerId, toCustomerId },
            cancellationToken);
        return moved;
    }
}
