// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Services;

/// <summary>
/// <see cref="IInventoryLedger"/> (INV-02): the stock side of a sale. It joins the caller's transaction (or opens and commits its own
/// when none is active) and never commits an outer one; a failed result writes nothing.
/// </summary>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
/// <param name="engine">Applies the movements to the ledger.</param>
/// <param name="store">Persistence port of the ledger.</param>
/// <param name="unitOfWork">Joins or opens the transaction.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="actor">The current caller.</param>
internal sealed class InventoryLedger(
    ICatalogReader catalog,
    StockLedgerEngine engine,
    IStockLedgerStore store,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor actor) : IInventoryLedger
{
    private const string SaleSource = "SALE";
    private const string ReceiptSource = "GOODS_RECEIPT";

    /// <inheritdoc />
    public async Task<Result<SaleStockResult>> RecordSaleAsync(SaleStockRequest request, CancellationToken cancellationToken = default)
    {
        var consumptions = request.Consumptions ?? [];
        if (request.Lines.Count == 0)
        {
            return StockLevelErrors.SaleLinesRequired();
        }

        for (var index = 0; index < request.Lines.Count; index++)
        {
            var quantity = request.Lines[index].Quantity;
            if (quantity <= 0 || decimal.Round(quantity, 3) != quantity)
            {
                return StockLevelErrors.InvalidSaleQuantity(index);
            }
        }

        for (var index = 0; index < consumptions.Count; index++)
        {
            var quantity = consumptions[index].Quantity;
            if (quantity <= 0 || decimal.Round(quantity, 3) != quantity)
            {
                return StockLevelErrors.InvalidSaleQuantity(request.Lines.Count + index);
            }
        }

        var variants = await catalog.GetVariantsAsync([.. request.Lines.Select(line => line.VariantId).Concat(consumptions.Select(item => item.VariantId)).Distinct()], cancellationToken);
        foreach (var variantId in request.Lines.Select(line => line.VariantId).Concat(consumptions.Select(item => item.VariantId)))
        {
            if (!variants.ContainsKey(variantId))
            {
                return StockLevelErrors.VariantNotFound(variantId);
            }
        }

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);

        var recorded = (await store.GetMovementsBySourceAsync(SaleSource, request.SaleId, cancellationToken))
            .Where(movement => movement.Type is MovementType.Sale or MovementType.ModifierConsumption)
            .ToList();
        Dictionary<Guid, decimal> costs = [];
        Dictionary<Guid, decimal> consumptionCostsByVariant = [];
        Dictionary<Guid, decimal> consumptionCostsByLine = [];
        if (recorded.Count > 0)
        {
            // Called again for the same sale (a retry of the caller): report what was recorded instead of selling the stock twice.
            costs = recorded.Where(movement => movement.Type == MovementType.Sale).ToDictionary(movement => movement.VariantId, movement => movement.UnitCost);
            consumptionCostsByVariant = recorded.Where(movement => movement.Type == MovementType.ModifierConsumption).GroupBy(movement => movement.VariantId).ToDictionary(group => group.Key, group => group.First().UnitCost);
        }
        else
        {
            var intents = request.Lines
                .Where(line => variants[line.VariantId].TrackStock)
                .GroupBy(line => line.VariantId)
                .Select(group => new MovementIntent(group.Key, MovementType.Sale, -group.Sum(line => line.Quantity), null, SaleSource, request.SaleId, null, null))
                .ToList();
            intents.AddRange(consumptions
                .Where(item => variants[item.VariantId].TrackStock)
                .Select(item => new MovementIntent(item.VariantId, MovementType.ModifierConsumption, -item.Quantity, null, SaleSource, request.SaleId, null, null, item.SaleLineId)));

            if (intents.Count > 0)
            {
                var prepared = await engine.PrepareAsync(new PostingRequest(request.BranchId, request.OfflineOrigin, intents), cancellationToken);
                if (prepared.IsFailure)
                {
                    return prepared.Error;
                }

                await engine.CommitAsync(prepared.Value, cancellationToken);
                costs = prepared.Value.Movements.Where(planned => planned.Movement.Type == MovementType.Sale).ToDictionary(planned => planned.Movement.VariantId, planned => planned.Applied.UnitCost);
                consumptionCostsByLine = prepared.Value.Movements
                    .Where(planned => planned.Intent.CorrelationId is not null)
                    .ToDictionary(planned => planned.Intent.CorrelationId!.Value, planned => planned.Applied.UnitCost);
            }
        }

        await scope.CommitAsync(cancellationToken);

        IReadOnlyList<SaleStockLine> lines =
        [
            .. request.Lines.Select(line =>
            {
                var variant = variants[line.VariantId];
                return variant.TrackStock
                    ? new SaleStockLine(line.VariantId, line.Quantity, costs.GetValueOrDefault(line.VariantId), true)
                    : new SaleStockLine(line.VariantId, line.Quantity, variant.Cost, false);
            }),
        ];
        IReadOnlyList<SaleStockConsumption> consumed =
        [
            .. consumptions.Select(item =>
            {
                var variant = variants[item.VariantId];
                return variant.TrackStock
                    ? new SaleStockConsumption(item.SaleLineId, item.VariantId, item.Quantity, consumptionCostsByLine.TryGetValue(item.SaleLineId, out var cost) ? cost : consumptionCostsByVariant.GetValueOrDefault(item.VariantId), true)
                    : new SaleStockConsumption(item.SaleLineId, item.VariantId, item.Quantity, variant.Cost, false);
            }),
        ];
        return new SaleStockResult(lines, consumed);
    }

    /// <inheritdoc />
    public async Task<Result> ReverseSaleAsync(Guid saleId, CancellationToken cancellationToken = default)
    {
        var sold = (await store.GetMovementsBySourceAsync(SaleSource, saleId, cancellationToken))
            .Where(movement => movement.Type is MovementType.Sale or MovementType.ModifierConsumption)
            .ToList();
        if (sold.Count == 0)
        {
            return Result.Success();
        }

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var branchId = sold[0].BranchId;
        var intents = sold
            .Select(movement => new MovementIntent(movement.VariantId, MovementType.SaleVoid, -movement.Quantity, movement.UnitCost, SaleSource, saleId, null, null))
            .ToList();

        var prepared = await engine.PrepareAsync(new PostingRequest(branchId, OfflineOrigin: false, intents), cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        // The rows are locked now: a reversal committed by a concurrent call is visible, which makes the operation idempotent under races.
        var alreadyVoided = (await store.GetMovementsBySourceAsync(SaleSource, saleId, cancellationToken)).Any(movement => movement.Type == MovementType.SaleVoid);
        if (alreadyVoided)
        {
            store.DiscardChanges();
            await scope.CommitAsync(cancellationToken);
            return Result.Success();
        }

        await engine.CommitAsync(prepared.Value, cancellationToken);
        await store.ResolveDiscrepanciesOfSaleAsync(saleId, actor.UserId, "The sale was voided", clock.UtcNow, cancellationToken);
        await scope.CommitAsync(cancellationToken);
        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<Result> RecordPurchaseReceiptAsync(PurchaseStockRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Lines.Count == 0)
        {
            return StockLevelErrors.LinesRequired();
        }

        for (var index = 0; index < request.Lines.Count; index++)
        {
            var line = request.Lines[index];
            if (line.Quantity <= 0 || decimal.Round(line.Quantity, 3) != line.Quantity)
            {
                return StockLevelErrors.InvalidSaleQuantity(index);
            }

            if (line.UnitCost < 0 || decimal.Round(line.UnitCost, 4) != line.UnitCost)
            {
                return StockLevelErrors.InvalidPurchaseCost(index);
            }
        }

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);

        // Called again for the same receipt (a retry of the caller): the stock already entered, do not enter it twice.
        var recorded = (await store.GetMovementsBySourceAsync(ReceiptSource, request.ReceiptId, cancellationToken)).Any(movement => movement.Type == MovementType.PurchaseReceipt);
        if (!recorded)
        {
            var intents = request.Lines
                .Select(line => new MovementIntent(line.VariantId, MovementType.PurchaseReceipt, line.Quantity, line.UnitCost, ReceiptSource, request.ReceiptId, null, null))
                .ToList();
            var prepared = await engine.PrepareAsync(new PostingRequest(request.BranchId, OfflineOrigin: false, intents), cancellationToken);
            if (prepared.IsFailure)
            {
                return prepared.Error;
            }

            await engine.CommitAsync(prepared.Value, cancellationToken);
        }

        await scope.CommitAsync(cancellationToken);
        return Result.Success();
    }
}
