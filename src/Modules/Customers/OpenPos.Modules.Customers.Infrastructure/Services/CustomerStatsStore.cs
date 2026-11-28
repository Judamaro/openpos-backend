// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>
/// Atomic writes of <c>customer_stats</c> and <c>customer_product_stats</c>. Every statement is a single upsert, so two workers handling events of
/// the same customer at once cannot lose an update.
/// </summary>
/// <param name="session">The database session (the transaction of the outbox delivery).</param>
internal sealed class CustomerStatsStore(IDbSession session)
{
    /// <summary>Adds a completed purchase.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="total">The total of the sale.</param>
    /// <param name="completedAt">When it was completed.</param>
    /// <param name="currency">The currency.</param>
    /// <param name="lines">The lines (variant, sku, name, quantity).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the rows are written.</returns>
    public async Task AddPurchaseAsync(Guid customerId, decimal total, DateTimeOffset completedAt, string currency, IReadOnlyCollection<StatLine> lines, CancellationToken cancellationToken)
    {
        await session.ExecuteAsync(
            """
            INSERT INTO customers.customer_stats AS stats (customer_id, purchases_count, total_spent, avg_ticket, last_purchase_at, currency, updated_at)
            VALUES (@customerId, 1, @total, round(@total, 4), @completedAt, @currency, now())
            ON CONFLICT (customer_id) DO UPDATE
               SET purchases_count = stats.purchases_count + 1,
                   total_spent = stats.total_spent + @total,
                   avg_ticket = round((stats.total_spent + @total) / (stats.purchases_count + 1), 4),
                   last_purchase_at = greatest(stats.last_purchase_at, @completedAt),
                   currency = coalesce(stats.currency, @currency),
                   updated_at = now()
            """,
            new { customerId, total, completedAt = completedAt.UtcDateTime, currency },
            cancellationToken);
        await AddUnitsAsync(customerId, lines, 1, cancellationToken);
    }

    /// <summary>Removes a voided purchase.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="total">The total of the sale.</param>
    /// <param name="lines">The lines of the sale.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the rows are written.</returns>
    public async Task RemovePurchaseAsync(Guid customerId, decimal total, IReadOnlyCollection<StatLine> lines, CancellationToken cancellationToken)
    {
        await session.ExecuteAsync(
            """
            INSERT INTO customers.customer_stats AS stats (customer_id, purchases_count, total_spent, avg_ticket, last_purchase_at, currency, updated_at)
            VALUES (@customerId, -1, -@total, 0, NULL, NULL, now())
            ON CONFLICT (customer_id) DO UPDATE
               SET purchases_count = stats.purchases_count - 1,
                   total_spent = stats.total_spent - @total,
                   avg_ticket = CASE WHEN stats.purchases_count - 1 > 0 THEN round((stats.total_spent - @total) / (stats.purchases_count - 1), 4) ELSE 0 END,
                   updated_at = now()
            """,
            new { customerId, total },
            cancellationToken);
        await AddUnitsAsync(customerId, lines, -1, cancellationToken);
    }

    /// <summary>Sets <c>last_purchase_at</c> (after a void that removed the latest purchase).</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="lastPurchaseAt">The new value, or null.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the row is written.</returns>
    public Task SetLastPurchaseAsync(Guid customerId, DateTimeOffset? lastPurchaseAt, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "UPDATE customers.customer_stats SET last_purchase_at = @lastPurchaseAt, updated_at = now() WHERE customer_id = @customerId",
            new { customerId, lastPurchaseAt = lastPurchaseAt?.UtcDateTime },
            cancellationToken);

    /// <summary>The stored <c>last_purchase_at</c> of a customer.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The instant, or null.</returns>
    public async Task<DateTimeOffset?> GetLastPurchaseAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var value = await session.ExecuteScalarAsync<DateTime?>("SELECT last_purchase_at FROM customers.customer_stats WHERE customer_id = @customerId", new { customerId }, cancellationToken);
        return value is { } at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc), TimeSpan.Zero) : null;
    }

    /// <summary>Replaces every row of both tables (the verification repair).</summary>
    /// <param name="stats">The recomputed metrics.</param>
    /// <param name="products">The recomputed product counters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the tables hold the new rows.</returns>
    public async Task ReplaceAllAsync(IReadOnlyCollection<ExpectedStats> stats, IReadOnlyCollection<ExpectedProduct> products, CancellationToken cancellationToken)
    {
        await session.ExecuteAsync("DELETE FROM customers.customer_product_stats", null, cancellationToken);
        await session.ExecuteAsync("DELETE FROM customers.customer_stats", null, cancellationToken);
        foreach (var row in stats)
        {
            await session.ExecuteAsync(
                """
                INSERT INTO customers.customer_stats (customer_id, purchases_count, total_spent, avg_ticket, last_purchase_at, currency, updated_at)
                VALUES (@CustomerId, @PurchasesCount, @TotalSpent, @AvgTicket, @LastPurchaseAt, @Currency, now())
                """,
                new { row.CustomerId, row.PurchasesCount, row.TotalSpent, row.AvgTicket, LastPurchaseAt = row.LastPurchaseAt?.UtcDateTime, row.Currency },
                cancellationToken);
        }

        foreach (var row in products)
        {
            await session.ExecuteAsync(
                """
                INSERT INTO customers.customer_product_stats (customer_id, variant_id, sku, name, units, updated_at)
                VALUES (@CustomerId, @VariantId, @Sku, @Name, @Units, now())
                """,
                row,
                cancellationToken);
        }
    }

    private async Task AddUnitsAsync(Guid customerId, IReadOnlyCollection<StatLine> lines, int sign, CancellationToken cancellationToken)
    {
        foreach (var line in lines.GroupBy(item => item.VariantId).Select(group => new StatLine(group.Key, group.First().Sku, group.First().Name, group.Sum(item => item.Quantity))))
        {
            await session.ExecuteAsync(
                """
                INSERT INTO customers.customer_product_stats AS product (customer_id, variant_id, sku, name, units, updated_at)
                VALUES (@customerId, @VariantId, @Sku, @Name, @units, now())
                ON CONFLICT (customer_id, variant_id) DO UPDATE
                   SET units = product.units + @units,
                       sku = CASE WHEN @units > 0 THEN @Sku ELSE product.sku END,
                       name = CASE WHEN @units > 0 THEN @Name ELSE product.name END,
                       updated_at = now()
                """,
                new { customerId, line.VariantId, line.Sku, line.Name, units = line.Quantity * sign },
                cancellationToken);
        }

        await session.ExecuteAsync("DELETE FROM customers.customer_product_stats WHERE customer_id = @customerId AND units <= 0", new { customerId }, cancellationToken);
    }
}
