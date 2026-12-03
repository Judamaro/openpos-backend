// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Counts;

/// <summary>
/// Posts a physical count atomically (INV-04 RN-8, RN-9): turns each counted line with a difference into a COUNT_ADJUST movement through the
/// <see cref="StockLedgerEngine"/>, checks the approval threshold, marks the count POSTED, audits it and publishes <c>stock.count_posted</c>.
/// Runs inside the command transaction, so any failure rolls everything back.
/// </summary>
/// <param name="engine">Applies the movements to the ledger.</param>
/// <param name="store">Persistence port of the ledger.</param>
/// <param name="settings">Inventory settings store.</param>
/// <param name="permissions">Evaluates the approval permission.</param>
/// <param name="actor">The current caller.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
public sealed class CountPoster(
    StockLedgerEngine engine,
    IStockLedgerStore store,
    IInventorySettingsStore settings,
    IPermissionEvaluator permissions,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit,
    IEventBus events)
{
    /// <summary>The reason code written on the movements of a count.</summary>
    public const string ReasonCode = "COUNT";

    /// <summary>The source type written on the movements of a count.</summary>
    public const string SourceType = "STOCK_COUNT";

    /// <summary>Applies the differences of a SUBMITTED count and marks it POSTED.</summary>
    /// <param name="count">The count to post, loaded with its lines under the row lock.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, or the failure that rejected the posting (COUNT_NOT_EDITABLE, COUNT_APPROVAL_REQUIRED, NOT_TRACKED...).</returns>
    public async Task<Result> PostAsync(StockCount count, CancellationToken cancellationToken)
    {
        if (count.Status != CountStatus.Submitted)
        {
            return StockCountErrors.NotEditable("post", count.Status);
        }

        var code = StockCount.Format(count.Number);
        var intents = count.LinesWithDifference()
            .Select(line => new MovementIntent(line.VariantId, MovementType.CountAdjust, line.EffectiveDifference!.Value, null, SourceType, count.Id, ReasonCode, $"Count {code}", line.Id))
            .ToList();

        // A count without differences changes nothing: there is no movement to prepare (the engine rejects an empty posting).
        StockPosting? posting = null;
        if (intents.Count > 0)
        {
            var prepared = await engine.PrepareAsync(new PostingRequest(count.BranchId, OfflineOrigin: false, intents), cancellationToken);
            if (prepared.IsFailure)
            {
                return prepared.Error;
            }

            posting = prepared.Value;
        }

        var total = decimal.Round(posting?.TotalValue ?? 0m, 4);
        Guid? approvedBy = null;
        var inventorySettings = await settings.GetAsync(cancellationToken);
        if (InventorySettings.RequiresApproval(total, inventorySettings.AdjustmentApprovalThreshold))
        {
            var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.InventoryCountApprove, cancellationToken);
            if (decision.IsFailure)
            {
                store.DiscardChanges();
                return decision.Error.Code == ErrorCodes.Forbidden
                    ? StockCountErrors.ApprovalRequired(total, inventorySettings.AdjustmentApprovalThreshold)
                    : decision.Error;
            }

            approvedBy = decision.Value.ViaOverride ? decision.Value.AuthorizedBy : actor.UserId;
        }

        var movements = (posting?.Movements ?? [])
            .Where(planned => planned.Intent.CorrelationId is not null)
            .ToDictionary(planned => planned.Intent.CorrelationId!.Value, planned => (planned.Applied.UnitCost, planned.Movement.Id));
        var posted = count.Post(actor.UserId, approvedBy, clock.UtcNow, movements);
        if (posted.IsFailure)
        {
            store.DiscardChanges();
            return posted.Error;
        }

        if (posting is null)
        {
            await store.SaveChangesAsync(cancellationToken);
        }
        else
        {
            await engine.CommitAsync(posting, cancellationToken);
        }

        var applied = (posting?.Movements ?? []).Select(planned => planned.Applied).ToList();
        var unitsIn = applied.Where(movement => movement.Quantity > 0).Sum(movement => movement.Quantity);
        var unitsOut = applied.Where(movement => movement.Quantity < 0).Sum(movement => -movement.Quantity);
        var valueDifference = decimal.Round(applied.Sum(movement => movement.Quantity * movement.UnitCost), 4);

        await audit.RecordAsync(
            new AuditEntry(
                "inventory.count.posted",
                "stock_count",
                count.Id.ToString(),
                After: new
                {
                    number = code,
                    count.BranchId,
                    scope = count.Scope.ToString().ToUpperInvariant(),
                    lines_adjusted = applied.Count,
                    units_in = unitsIn,
                    units_out = unitsOut,
                    total_value = total,
                    value_difference = valueDifference,
                    approved_by = approvedBy,
                },
                BranchId: count.BranchId),
            cancellationToken);
        await events.PublishAsync(new StockCountPosted(count.Id, count.BranchId, count.Number, applied.Count, unitsIn, unitsOut, valueDifference), count.BranchId, cancellationToken);
        return Result.Success();
    }
}
