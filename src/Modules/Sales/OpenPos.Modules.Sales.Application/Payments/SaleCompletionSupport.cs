// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Payments;

/// <summary>
/// The parts of completing a sale that do not depend on how it was paid, shared by <c>complete</c> (PAG-01) and by the last payment of a layaway
/// (PAG-03 RN-3): the stock movements with the cost snapshots (INV-02, CAT-05) and the integration events.
/// </summary>
/// <param name="inventory">The stock ledger of Inventory.</param>
/// <param name="catalog">The catalog (modifier options).</param>
/// <param name="events">The event bus.</param>
internal sealed class SaleCompletionSupport(IInventoryLedger inventory, ICatalogReader catalog, IEventBus events)
{
    /// <summary>The stock a sale takes out: its lines and the consumptions of its modifier sub-lines.</summary>
    /// <param name="sale">The sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The request for Inventory, with the modifier consumptions planned.</returns>
    public async Task<(SaleStockRequest Request, List<SaleLine> StockLines, List<(SaleLine Line, Guid VariantId, decimal Quantity, decimal PerUnit)> Consumed)> PlanStockAsync(Sale sale, CancellationToken cancellationToken)
    {
        // Modifier sub-lines carry the variant of their parent: they never sell stock themselves, they only consume what their option says (CAT-05 RN-6).
        var stockLines = sale.Lines.Where(line => !line.IsModifier).OrderBy(line => line.LineNo).ToList();
        var consumed = await PlanConsumptionsAsync(sale, cancellationToken);
        var request = new SaleStockRequest(
            sale.BranchId,
            sale.Id,
            sale.OfflineOrigin,
            [.. stockLines.Select(line => new SaleStockLineRequest(line.VariantId, line.Quantity))],
            [.. consumed.Select(item => new SaleStockConsumptionRequest(item.VariantId, item.Quantity, item.Line.Id))]);
        return (request, stockLines, consumed);
    }

    /// <summary>Writes the SALE and MODIFIER_CONSUMPTION movements of the sale and records the cost snapshots in its lines.</summary>
    /// <param name="sale">The sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or INSUFFICIENT_STOCK and the other failures of Inventory.</returns>
    public async Task<Result> RecordStockAsync(Sale sale, CancellationToken cancellationToken)
    {
        var (request, stockLines, consumed) = await PlanStockAsync(sale, cancellationToken);
        var stock = await inventory.RecordSaleAsync(request, cancellationToken);
        if (stock.IsFailure)
        {
            return stock.Error;
        }

        var costs = stockLines.Select((line, index) => (line.Id, stock.Value.Lines[index].UnitCost)).ToDictionary(pair => pair.Id, pair => pair.UnitCost);
        foreach (var result in stock.Value.Consumptions)
        {
            // The sub-line carries the cost consumed per unit of its parent: what one unit of the consumed variant costs times what an option consumes per unit.
            var item = consumed.First(candidate => candidate.Line.Id == result.SaleLineId);
            costs[item.Line.Id] = decimal.Round(result.UnitCost * item.PerUnit, 4, MidpointRounding.AwayFromZero);
        }

        sale.RecordCostSnapshots(costs);
        return Result.Success();
    }

    /// <summary>Publishes <c>sale.completed</c> (with every payment of the sale) and one <c>payment.captured</c> per payment.</summary>
    /// <param name="sale">The completed sale.</param>
    /// <param name="now">The completion instant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the events are in the outbox.</returns>
    public async Task PublishCompletedAsync(Sale sale, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await events.PublishAsync(SaleEventFactory.Completed(sale, now), sale.BranchId, cancellationToken);
        foreach (var payment in sale.Payments.OrderBy(payment => payment.Position))
        {
            await events.PublishAsync(
                new PaymentCaptured(
                    payment.Id,
                    sale.Id,
                    sale.TicketNumber!,
                    sale.BranchId,
                    payment.CashSessionId,
                    payment.MethodId,
                    payment.MethodCode,
                    ReceiptBuilder.KindName(payment.Kind),
                    sale.Currency,
                    payment.Amount,
                    payment.TenderedAmount,
                    payment.ChangeAmount,
                    payment.Reference,
                    now),
                sale.BranchId,
                cancellationToken);
        }
    }

    /// <summary>The stock every modifier option with <c>consumes_variant_id</c> takes: <c>consumes_quantity x quantity of the parent</c>, in thousandths.</summary>
    private async Task<List<(SaleLine Line, Guid VariantId, decimal Quantity, decimal PerUnit)>> PlanConsumptionsAsync(Sale sale, CancellationToken cancellationToken)
    {
        var modifiers = sale.Lines.Where(line => line.IsModifier && line.ModifierOptionId is not null).OrderBy(line => line.LineNo).ToList();
        var planned = new List<(SaleLine, Guid, decimal, decimal)>();
        if (modifiers.Count == 0)
        {
            return planned;
        }

        var options = await catalog.GetModifierOptionsAsync([.. modifiers.Select(line => line.ModifierOptionId!.Value).Distinct()], cancellationToken);
        foreach (var line in modifiers)
        {
            if (!options.TryGetValue(line.ModifierOptionId!.Value, out var option) || option.ConsumesVariantId is not { } variantId || option.ConsumesQuantity is not { } perUnit)
            {
                continue;
            }

            var parent = sale.Lines.First(candidate => candidate.Id == line.ParentLineId);
            var quantity = Math.Max(0.001m, decimal.Round(perUnit * parent.Quantity, 3, MidpointRounding.AwayFromZero));
            planned.Add((line, variantId, quantity, perUnit));
        }

        return planned;
    }
}
