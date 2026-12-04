// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Consumers;

/// <summary>
/// Updates <c>customer_stats</c> and the product counters when a sale is completed (CLI-02 RN-3). Consumidor final is not tracked. The outbox
/// delivers it at least once and the inbox row makes it effectively once.
/// </summary>
/// <param name="store">The stats store.</param>
internal sealed class SaleCompletedStatsConsumer(CustomerStatsStore store) : IIntegrationEventHandler<SaleCompleted>
{
    /// <inheritdoc />
    public async Task HandleAsync(IntegrationEventEnvelope<SaleCompleted> envelope, CancellationToken cancellationToken)
    {
        var sale = envelope.Payload;
        if (sale.CustomerId == Guid.Empty || sale.CustomerId == CustomerIds.ConsumidorFinal)
        {
            return;
        }

        await store.AddPurchaseAsync(
            sale.CustomerId,
            sale.Total,
            sale.CompletedAt,
            sale.Currency,
            [.. sale.Lines.Where(line => !line.IsModifier).Select(line => new StatLine(line.VariantId, line.Sku, line.Name, line.Quantity))],
            cancellationToken);
    }
}
