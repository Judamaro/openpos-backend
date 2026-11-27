// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Catalog.Contracts;
using OpenPos.Modules.Inventory.Application.Abstractions;
using OpenPos.Modules.Inventory.Application.Ledger;
using OpenPos.Modules.Inventory.Contracts;
using OpenPos.Modules.Inventory.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Inventory.Infrastructure.Services;

/// <summary>
/// <see cref="IInventoryLedger"/> (INV-02): the stock side of a sale. It joins the caller's transaction (or opens and commits its own
/// when none is active) and never commits an outer one; a failed result writes nothing.
/// </summary>
internal sealed class InventoryLedger(
    ICatalogReader catalog,
    StockLedgerEngine engine,
    IStockLedgerStore store,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor actor) : IInventoryLedger
{
    private const string SaleSource = "SALE";

    public async Task<Result<IReadOnlyList<SaleStockLine>>> RecordSaleAsync(SaleStockRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Lines.Count == 0)
        {
            return Error.Validation("lines", "a sale needs at least one line", "required");
        }

        for (var i = 0; i < request.Lines.Count; i++)
        {
            var quantity = request.Lines[i].Quantity;
            if (quantity <= 0 || decimal.Round(quantity, 3) != quantity)
            {
                return Error.Validation($"lines[{i}].quantity", "must be greater than zero with at most 3 decimals", ErrorCodes.InvalidQuantity);
            }
        }

        var variants = await catalog.GetVariantsAsync([.. request.Lines.Select(l => l.VariantId).Distinct()], cancellationToken);
        foreach (var line in request.Lines)
        {
            if (!variants.ContainsKey(line.VariantId))
            {
                return Error.NotFound($"Variant {line.VariantId} not found");
            }
        }

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);

        var recorded = (await store.GetMovementsBySourceAsync(SaleSource, request.SaleId, cancellationToken)).Where(m => m.Type == MovementType.Sale).ToList();
        Dictionary<Guid, decimal> costs;
        if (recorded.Count > 0)
        {
            // Called again for the same sale (a retry of the caller): report what was recorded instead of selling the stock twice.
            costs = recorded.ToDictionary(m => m.VariantId, m => m.UnitCost);
        }
        else
        {
            var tracked = request.Lines
                .Where(l => variants[l.VariantId].TrackStock)
                .GroupBy(l => l.VariantId)
                .Select(g => new MovementIntent(g.Key, MovementType.Sale, -g.Sum(l => l.Quantity), null, SaleSource, request.SaleId, null, null))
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
                costs = prepared.Value.Movements.ToDictionary(m => m.Movement.VariantId, m => m.Applied.UnitCost);
            }
        }

        await scope.CommitAsync(cancellationToken);

        IReadOnlyList<SaleStockLine> lines =
        [
            .. request.Lines.Select(l =>
            {
                var variant = variants[l.VariantId];
                return variant.TrackStock
                    ? new SaleStockLine(l.VariantId, l.Quantity, costs.GetValueOrDefault(l.VariantId), true)
                    : new SaleStockLine(l.VariantId, l.Quantity, variant.Cost, false);
            }),
        ];
        return Result<IReadOnlyList<SaleStockLine>>.Success(lines);
    }

    public async Task<Result> ReverseSaleAsync(Guid saleId, CancellationToken cancellationToken = default)
    {
        var sold = (await store.GetMovementsBySourceAsync(SaleSource, saleId, cancellationToken)).Where(m => m.Type == MovementType.Sale).ToList();
        if (sold.Count == 0)
        {
            return Result.Success();
        }

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var branchId = sold[0].BranchId;
        var intents = sold
            .Select(m => new MovementIntent(m.VariantId, MovementType.SaleVoid, -m.Quantity, m.UnitCost, SaleSource, saleId, null, null))
            .ToList();

        var prepared = await engine.PrepareAsync(new PostingRequest(branchId, OfflineOrigin: false, intents), cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        // The rows are locked now: a reversal committed by a concurrent call is visible, which makes the operation idempotent under races.
        var alreadyVoided = (await store.GetMovementsBySourceAsync(SaleSource, saleId, cancellationToken)).Any(m => m.Type == MovementType.SaleVoid);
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
}
