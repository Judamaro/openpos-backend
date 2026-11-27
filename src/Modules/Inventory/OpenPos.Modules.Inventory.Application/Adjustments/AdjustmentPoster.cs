// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Catalog.Contracts;
using OpenPos.Modules.Inventory.Application.Abstractions;
using OpenPos.Modules.Inventory.Application.Ledger;
using OpenPos.Modules.Inventory.Contracts.Events;
using OpenPos.Modules.Inventory.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Inventory.Application.Adjustments;

/// <summary>
/// Posts an adjustment atomically (INV-01 RN-6): locks and applies its movements, checks the approval threshold, writes the ledger,
/// marks the adjustment POSTED (and the original REVERSED for a reversal), audits it and publishes <c>stock.adjusted</c>.
/// Runs inside the command transaction, so any failure rolls everything back.
/// </summary>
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
    public async Task<Result<IReadOnlyDictionary<Guid, SellableVariant>>> LoadVariantsAsync(IEnumerable<Guid> variantIds, CancellationToken cancellationToken)
    {
        var ids = variantIds.Distinct().ToArray();
        var variants = await catalog.GetVariantsAsync(ids, cancellationToken);
        foreach (var id in ids)
        {
            if (!variants.TryGetValue(id, out var variant))
            {
                return Error.NotFound($"Variant {id} not found");
            }

            if (variant.IsDeleted)
            {
                return Error.From(ErrorCodes.VariantInactive, detail: $"{variant.Sku} was deleted");
            }

            if (!variant.TrackStock)
            {
                return Error.From(ErrorCodes.NotTracked, detail: $"{variant.Sku} does not track stock");
            }
        }

        return Result<IReadOnlyDictionary<Guid, SellableVariant>>.Success(variants);
    }

    public async Task<Result> PostAsync(StockAdjustment adjustment, StockAdjustment? original, string auditAction, CancellationToken cancellationToken)
    {
        var intents = adjustment.Lines
            .Select(l => new MovementIntent(
                l.VariantId,
                l.QuantityDelta > 0 ? MovementType.AdjustmentIn : MovementType.AdjustmentOut,
                l.QuantityDelta,
                l.QuantityDelta > 0 ? l.UnitCost : null,
                "ADJUSTMENT",
                adjustment.Id,
                adjustment.ReasonCode,
                adjustment.Note,
                l.Id))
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
                    ? Error.From(ErrorCodes.AdjustmentApprovalRequired, detail: $"The adjustment is worth {total:0.####}, above the approval threshold of {inventorySettings.AdjustmentApprovalThreshold:0.####}")
                        .WithExtension("value", total.ToString("F4", System.Globalization.CultureInfo.InvariantCulture))
                        .WithExtension("threshold", inventorySettings.AdjustmentApprovalThreshold.ToString("F4", System.Globalization.CultureInfo.InvariantCulture))
                    : decision.Error;
            }
        }

        var costs = posting.Movements
            .Where(m => m.Intent.CorrelationId is not null)
            .GroupBy(m => m.Intent.CorrelationId!.Value)
            .ToDictionary(g => g.Key, g => g.First().Applied.UnitCost);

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
                    lines = adjustment.Lines.Select(l => new { l.VariantId, l.QuantityDelta, l.UnitCost }),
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
