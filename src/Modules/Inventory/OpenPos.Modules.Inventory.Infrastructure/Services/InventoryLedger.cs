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
    public async Task<Result<IReadOnlyList<SaleStockLine>>> RecordSaleAsync(SaleStockRequest request, CancellationToken cancellationToken = default)
    {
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

        var variants = await catalog.GetVariantsAsync([.. request.Lines.Select(line => line.VariantId).Distinct()], cancellationToken);
        foreach (var line in request.Lines)
        {
            if (!variants.ContainsKey(line.VariantId))
            {
                return StockLevelErrors.VariantNotFound(line.VariantId);
            }
        }

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);

        var recorded = (await store.GetMovementsBySourceAsync(SaleSource, request.SaleId, cancellationToken)).Where(movement => movement.Type == MovementType.Sale).ToList();
        Dictionary<Guid, decimal> costs;
        if (recorded.Count > 0)
        {
            // Called again for the same sale (a retry of the caller): report what was recorded instead of selling the stock twice.
            costs = recorded.ToDictionary(movement => movement.VariantId, movement => movement.UnitCost);
        }
        else
        {
            var tracked = request.Lines
                .Where(line => variants[line.VariantId].TrackStock)
                .GroupBy(line => line.VariantId)
                .Select(group => new MovementIntent(group.Key, MovementType.Sale, -group.Sum(line => line.Quantity), null, SaleSource, request.SaleId, null, null))
                .ToList();

            costs = [];
            if (tracked.Count > 0)
            {
                var prepared = await engine.PrepareAsync(new PostingRequest(request.BranchId, request.OfflineOrigin, tracked), cancellationToken);
                if (prepared.IsFailure)
                {
                    return prepared.Error;
                }

                await engine.CommitAsync(prepared.Value, cancellationToken);
                costs = prepared.Value.Movements.ToDictionary(planned => planned.Movement.VariantId, planned => planned.Applied.UnitCost);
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
        return Result<IReadOnlyList<SaleStockLine>>.Success(lines);
    }

    /// <inheritdoc />
    public async Task<Result> ReverseSaleAsync(Guid saleId, CancellationToken cancellationToken = default)
    {
        var sold = (await store.GetMovementsBySourceAsync(SaleSource, saleId, cancellationToken)).Where(movement => movement.Type == MovementType.Sale).ToList();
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
