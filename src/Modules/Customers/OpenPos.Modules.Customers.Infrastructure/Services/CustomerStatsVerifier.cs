// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>
/// Recomputes <c>customer_stats</c> and the product counters from scratch from the sales of Sales (through <see cref="ICustomerSalesQuery"/>),
/// compares them with the stored rows and optionally repairs the drift. Run daily by <see cref="CustomerStatsVerificationJob"/>.
/// </summary>
/// <param name="session">The database session.</param>
/// <param name="sales">The Sales contract.</param>
/// <param name="store">The stats store.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="logger">The logger.</param>
internal sealed class CustomerStatsVerifier(IDbSession session, ICustomerSalesQuery sales, CustomerStatsStore store, IUnitOfWork unitOfWork, ILogger<CustomerStatsVerifier> logger)
{
    /// <summary>Verifies the stats.</summary>
    /// <param name="repair">Whether to replace the stored rows with the recomputed ones when they differ.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<CustomerStatsVerification> VerifyAsync(bool repair, CancellationToken cancellationToken = default)
    {
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);

        var expectedStats = new Dictionary<Guid, ExpectedStats>();
        var expectedProducts = new Dictionary<(Guid Customer, Guid Variant), ExpectedProduct>();
        await foreach (var purchase in sales.StreamPurchasesAsync(cancellationToken))
        {
            expectedStats.TryGetValue(purchase.CustomerId, out var current);
            var count = (current?.PurchasesCount ?? 0) + 1;
            var total = (current?.TotalSpent ?? 0m) + purchase.Total;
            expectedStats[purchase.CustomerId] = new ExpectedStats(
                purchase.CustomerId,
                count,
                total,
                CustomerStats.AverageTicket(count, total),
                current?.LastPurchaseAt is { } last && last > purchase.CompletedAt ? last : purchase.CompletedAt,
                current?.Currency);
            foreach (var line in purchase.Lines)
            {
                var key = (purchase.CustomerId, line.VariantId);
                expectedProducts[key] = expectedProducts.TryGetValue(key, out var existing)
                    ? existing with { Units = existing.Units + line.Quantity, Sku = line.Sku, Name = line.Name }
                    : new ExpectedProduct(purchase.CustomerId, line.VariantId, line.Sku, line.Name, line.Quantity);
            }
        }

        var storedStats = (await session.QueryAsync<StoredStats>(
            "SELECT customer_id AS CustomerId, purchases_count AS PurchasesCount, total_spent AS TotalSpent, last_purchase_at AS LastPurchaseAt FROM customers.customer_stats",
            null,
            cancellationToken)).ToDictionary(row => row.CustomerId);
        var storedProducts = (await session.QueryAsync<StoredProduct>(
            "SELECT customer_id AS CustomerId, variant_id AS VariantId, units AS Units FROM customers.customer_product_stats",
            null,
            cancellationToken)).ToDictionary(row => (row.CustomerId, row.VariantId));

        var drifted = new HashSet<Guid>();
        foreach (var customer in expectedStats.Keys.Concat(storedStats.Keys).Distinct())
        {
            expectedStats.TryGetValue(customer, out var expected);
            storedStats.TryGetValue(customer, out var stored);
            var expectedCount = expected?.PurchasesCount ?? 0;
            var expectedTotal = expected?.TotalSpent ?? 0m;
            if ((stored?.PurchasesCount ?? 0) != expectedCount
                || (stored?.TotalSpent ?? 0m) != expectedTotal
                || Truncate(stored?.LastPurchaseAt) != Truncate(expected?.LastPurchaseAt))
            {
                drifted.Add(customer);
            }
        }

        foreach (var key in expectedProducts.Keys.Concat(storedProducts.Keys).Distinct())
        {
            if ((expectedProducts.TryGetValue(key, out var expected) ? expected.Units : 0m) != (storedProducts.TryGetValue(key, out var stored) ? stored.Units : 0m))
            {
                drifted.Add(key.Item1);
            }
        }

        var repaired = false;
        if (drifted.Count > 0)
        {
            logger.LogWarning("customer_stats drift detected for {Count} customer(s)", drifted.Count);
            if (repair)
            {
                var currency = await session.ExecuteScalarAsync<string?>("SELECT base_currency FROM organization.business_settings LIMIT 1", null, cancellationToken);
                await store.ReplaceAllAsync(
                    [.. expectedStats.Values.Select(row => row with { Currency = row.Currency ?? currency })],
                    [.. expectedProducts.Values],
                    cancellationToken);
                repaired = true;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return new CustomerStatsVerification(expectedStats.Keys.Concat(storedStats.Keys).Distinct().Count(), drifted.Count, repaired);
    }

    private static long? Truncate(DateTimeOffset? value) => value?.UtcTicks / 10;

    private static long? Truncate(DateTime? value) => value is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc).Ticks / 10 : null;

    private sealed class StoredStats
    {
        public Guid CustomerId { get; set; }

        public int PurchasesCount { get; set; }

        public decimal TotalSpent { get; set; }

        public DateTime? LastPurchaseAt { get; set; }
    }

    private sealed class StoredProduct
    {
        public Guid CustomerId { get; set; }

        public Guid VariantId { get; set; }

        public decimal Units { get; set; }
    }
}
