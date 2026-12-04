// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Consumers;

/// <summary>
/// Takes a voided sale out of <c>customer_stats</c> (CLI-02 RN-2: voided sales never count). When the voided sale was the latest purchase, the new
/// latest one is read from Sales through <see cref="ICustomerSalesQuery"/>.
/// </summary>
/// <param name="store">The stats store.</param>
/// <param name="sales">The Sales contract.</param>
internal sealed class SaleVoidedStatsConsumer(CustomerStatsStore store, ICustomerSalesQuery sales) : IIntegrationEventHandler<SaleVoided>
{
    /// <inheritdoc />
    public async Task HandleAsync(IntegrationEventEnvelope<SaleVoided> envelope, CancellationToken cancellationToken)
    {
        var sale = envelope.Payload;
        if (sale.CustomerId == Guid.Empty || sale.CustomerId == CustomerIds.ConsumidorFinal)
        {
            return;
        }

        await store.RemovePurchaseAsync(
            sale.CustomerId,
            sale.Total,
            [.. sale.Lines.Where(line => !line.IsModifier).Select(line => new StatLine(line.VariantId, line.Sku, line.Name, line.Quantity))],
            cancellationToken);

        if (sale.CompletedAt is { } completedAt && await store.GetLastPurchaseAsync(sale.CustomerId, cancellationToken) is { } last && last <= completedAt)
        {
            await store.SetLastPurchaseAsync(sale.CustomerId, await sales.GetLastPurchaseAtAsync(sale.CustomerId, cancellationToken), cancellationToken);
        }
    }
}
