// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>Dapper read side of the customer stats.</summary>
/// <param name="session">The database session.</param>
internal sealed class CustomerStatsReader(IDbSession session) : ICustomerStatsReader
{
    /// <inheritdoc />
    public async Task<CustomerStatsView?> GetAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<StatsRow>(
            "SELECT purchases_count, total_spent, avg_ticket, last_purchase_at, currency, updated_at FROM customers.customer_stats WHERE customer_id = @customerId",
            new { customerId },
            cancellationToken);
        if (row is null)
        {
            return null;
        }

        var top = (await session.QueryAsync<TopRow>(
            "SELECT variant_id, sku, name, units FROM customers.customer_product_stats WHERE customer_id = @customerId AND units > 0 ORDER BY units DESC, name, variant_id LIMIT 5",
            new { customerId },
            cancellationToken)).Select(product => new TopProductView(product.VariantId, product.Sku, product.Name, product.Units)).ToList();
        return new CustomerStatsView(
            row.PurchasesCount,
            row.TotalSpent,
            row.AvgTicket,
            row.LastPurchaseAt is { } last ? new DateTimeOffset(DateTime.SpecifyKind(last, DateTimeKind.Utc), TimeSpan.Zero) : null,
            row.Currency,
            new DateTimeOffset(DateTime.SpecifyKind(row.UpdatedAt, DateTimeKind.Utc), TimeSpan.Zero),
            top);
    }

    private sealed class StatsRow
    {
        public int PurchasesCount { get; set; }

        public decimal TotalSpent { get; set; }

        public decimal AvgTicket { get; set; }

        public DateTime? LastPurchaseAt { get; set; }

        public string? Currency { get; set; }

        public DateTime UpdatedAt { get; set; }
    }

    private sealed class TopRow
    {
        public Guid VariantId { get; set; }

        public string Sku { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public decimal Units { get; set; }
    }
}
