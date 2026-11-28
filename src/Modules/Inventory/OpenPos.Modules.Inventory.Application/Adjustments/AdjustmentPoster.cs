// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Adjustments;

/// <summary>
/// Posts an adjustment atomically (INV-01 RN-6): locks and applies its movements, checks the approval threshold, writes the ledger,
/// marks the adjustment POSTED (and the original REVERSED for a reversal), audits it and publishes <c>stock.adjusted</c>.
/// Runs inside the command transaction, so any failure rolls everything back.
/// </summary>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
/// <param name="engine">Applies the movements to the ledger.</param>
/// <param name="store">Persistence port of the ledger.</param>
/// <param name="settings">Inventory settings store.</param>
/// <param name="permissions">Evaluates the approval permission.</param>
/// <param name="actor">The current caller.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
public sealed class AdjustmentPoster(
    ICatalogReader catalog,
    StockLedgerEngine engine,
    IStockLedgerStore store,
    IInventorySettingsStore settings,
    IPermissionEvaluator permissions,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit,
    IEventBus events)
{
    /// <summary>Variants must exist, be live and track stock (NOT_TRACKED); returns them for later use.</summary>
    /// <param name="variantIds">The variants of the adjustment lines.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The variants by id, or the first failure.</returns>
    public async Task<Result<IReadOnlyDictionary<Guid, SellableVariant>>> LoadVariantsAsync(IEnumerable<Guid> variantIds, CancellationToken cancellationToken)
    {
        var ids = variantIds.Distinct().ToArray();
        var variants = await catalog.GetVariantsAsync(ids, cancellationToken);
        foreach (var id in ids)
        {
            if (!variants.TryGetValue(id, out var variant))
            {
                return StockLevelErrors.VariantNotFound(id);
            }

            if (variant.IsDeleted)
            {
                return StockLevelErrors.VariantDeleted(variant.Sku);
            }

            if (!variant.TrackStock)
            {
                return StockLevelErrors.NotTracked(variant.Sku);
            }
        }

        return Result<IReadOnlyDictionary<Guid, SellableVariant>>.Success(variants);
    }

    /// <summary>Applies the movements of the adjustment, checks approval and marks it POSTED (the original REVERSED for a reversal).</summary>
    /// <param name="adjustment">The adjustment to post.</param>
    /// <param name="original">The adjustment being reverted, or null.</param>
    /// <param name="auditAction">Audit action name to record.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, or the failure that rejected the posting.</returns>
    public async Task<Result> PostAsync(StockAdjustment adjustment, StockAdjustment? original, string auditAction, CancellationToken cancellationToken)
    {
        var intents = adjustment.Lines
            .Select(line => new MovementIntent(
                line.VariantId,
                line.QuantityDelta > 0 ? MovementType.AdjustmentIn : MovementType.AdjustmentOut,
                line.QuantityDelta,
                line.QuantityDelta > 0 ? line.UnitCost : null,
                "ADJUSTMENT",
                adjustment.Id,
                adjustment.ReasonCode,
                adjustment.Note,
                line.Id))
            .ToList();

        var prepared = await engine.PrepareAsync(new PostingRequest(adjustment.BranchId, OfflineOrigin: false, intents), cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        var posting = prepared.Value;
        var total = decimal.Round(posting.TotalValue, 4);
        var inventorySettings = await settings.GetAsync(cancellationToken);
        if (InventorySettings.RequiresApproval(total, inventorySettings.AdjustmentApprovalThreshold))
        {
            var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.InventoryAdjustApprove, cancellationToken);
            if (decision.IsFailure)
            {
                store.DiscardChanges();
                return decision.Error.Code == ErrorCodes.Forbidden
                    ? StockAdjustmentErrors.ApprovalRequired(total, inventorySettings.AdjustmentApprovalThreshold)
                    : decision.Error;
            }
        }

        var costs = posting.Movements
            .Where(planned => planned.Intent.CorrelationId is not null)
            .GroupBy(planned => planned.Intent.CorrelationId!.Value)
            .ToDictionary(group => group.Key, group => group.First().Applied.UnitCost);
        var now = clock.UtcNow;
        var posted = adjustment.Post(actor.UserId, now, costs, total);
        if (posted.IsFailure)
        {
            store.DiscardChanges();
            return posted.Error;
        }

        if (original is not null)
        {
            var reversed = original.MarkReversed();
            if (reversed.IsFailure)
            {
                store.DiscardChanges();
                return reversed.Error;
            }
        }

        await engine.CommitAsync(posting, cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                auditAction,
                "stock_adjustment",
                adjustment.Id.ToString(),
                After: new
                {
                    number = StockAdjustment.Format(adjustment.Number),
                    adjustment.BranchId,
                    adjustment.ReasonCode,
                    adjustment.Note,
                    reverses_id = adjustment.ReversesId,
                    total_value = total,
                    lines = adjustment.Lines.Select(line => new { line.VariantId, line.QuantityDelta, line.UnitCost }),
                },
                BranchId: adjustment.BranchId),
            cancellationToken);
        await events.PublishAsync(
            new StockAdjusted(adjustment.Id, adjustment.Number, adjustment.BranchId, adjustment.ReversesId is null ? "POSTED" : "REVERSAL_POSTED", adjustment.ReasonCode, adjustment.ReversesId, adjustment.Lines.Count, total),
            adjustment.BranchId,
            cancellationToken);
        return Result.Success();
    }
}
