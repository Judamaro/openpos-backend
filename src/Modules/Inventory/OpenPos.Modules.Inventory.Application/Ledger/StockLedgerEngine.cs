// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Ledger;

/// <summary>
/// The single place that turns requested stock changes into ledger rows (INV-01, INV-02, INV-03): it locks the stock rows in
/// ascending variant order, lets <see cref="StockLevel"/> apply each movement, then persists movements, alerts and discrepancies and
/// writes the events to the outbox. Used by adjustments, the initial-stock import and the sale contract; it never commits a transaction.
/// </summary>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
/// <param name="store">Persistence port of the ledger.</param>
/// <param name="events">Outbox publisher.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="actor">The current caller.</param>
public sealed class StockLedgerEngine(ICatalogReader catalog, IStockLedgerStore store, IEventBus events, IClock clock, ICurrentActor actor)
{
    /// <summary>Locks the rows and applies every intent in memory. Fails without leaving tracked changes behind.</summary>
    /// <param name="request">The changes to apply.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The prepared posting, or the first failure.</returns>
    public async Task<Result<StockPosting>> PrepareAsync(PostingRequest request, CancellationToken cancellationToken)
    {
        if (request.Intents.Count == 0)
        {
            return StockLevelErrors.LinesRequired();
        }

        var variantIds = request.Intents.Select(intent => intent.VariantId).Distinct().Order().ToArray();
        var variants = await catalog.GetVariantsAsync(variantIds, cancellationToken);
        foreach (var id in variantIds)
        {
            if (!variants.TryGetValue(id, out var variant))
            {
                return StockLevelErrors.VariantNotFound(id);
            }

            if (!variant.TrackStock)
            {
                return StockLevelErrors.NotTracked(variant.Sku);
            }
        }

        var levels = await store.LockLevelsAsync(request.BranchId, variantIds, cancellationToken);
        var alerts = new Dictionary<Guid, StockAlert>(await store.GetActiveAlertsAsync(request.BranchId, variantIds, cancellationToken));
        var now = clock.UtcNow;
        var planned = new List<PlannedMovement>(request.Intents.Count);
        var shortages = new Dictionary<Guid, (decimal Requested, decimal Available)>();

        // Ascending variant id, stable within a variant: the same order as the row locks.
        foreach (var intent in request.Intents.OrderBy(intent => intent.VariantId))
        {
            var level = levels[intent.VariantId];
            var variant = variants[intent.VariantId];
            var threshold = StockLevel.EffectiveThreshold(level.LowStockThreshold, variant.LowStockThreshold);
            var cost = intent.UnitCost ?? (level.AvgCost > 0 ? level.AvgCost : variant.Cost);
            var available = level.Available;
            var applied = level.Apply(
                new MovementInput(intent.Type, intent.Quantity, intent.Quantity > 0 ? cost : null, variant.AllowNegativeStock || request.OfflineOrigin || MovementTypes.IgnoresNegativeStockRule(intent.Type), threshold),
                now);
            if (applied.IsFailure)
            {
                if (applied.Error.Code == ErrorCodes.InsufficientStock)
                {
                    shortages[intent.VariantId] = shortages.TryGetValue(intent.VariantId, out var previous)
                        ? (previous.Requested + -intent.Quantity, previous.Available)
                        : (-intent.Quantity, available);
                    continue;
                }

                store.DiscardChanges();
                return applied.Error.WithDetail($"{variant.Sku}: {applied.Error.Detail}");
            }

            var movement = StockMovement.Record(
                request.BranchId,
                intent.VariantId,
                applied.Value,
                intent.SourceType,
                intent.SourceId,
                intent.ReasonCode,
                intent.Note,
                actor.UserId,
                now,
                request.OfflineOrigin);
            planned.Add(new PlannedMovement(intent, movement, applied.Value, variant, threshold));
        }

        if (shortages.Count > 0)
        {
            store.DiscardChanges();
            var items = shortages
                .OrderBy(shortage => shortage.Key)
                .Select(shortage => new InsufficientStockItem(shortage.Key, variants[shortage.Key].Sku, shortage.Value.Requested, shortage.Value.Available))
                .ToList();
            var detail = string.Join("; ", items.Select(item => $"{item.Sku}: requested {item.Requested:0.###}, available {item.Available:0.###}"));
            return StockLevelErrors.InsufficientStockOfVariants(detail, items);
        }

        return new StockPosting(request.BranchId, request.OfflineOrigin, planned, alerts);
    }

    /// <summary>Persists the prepared movements with their alerts and discrepancies and publishes the events (same transaction).</summary>
    /// <param name="posting">The posting returned by <see cref="PrepareAsync"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when everything is saved and published.</returns>
    public async Task CommitAsync(StockPosting posting, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var low = new List<StockLow>();
        var replenished = new List<StockReplenished>();
        var negatives = new List<StockNegativeDetected>();

        foreach (var plan in posting.Movements)
        {
            var applied = plan.Applied;
            var variant = plan.Variant;
            store.Add(plan.Movement);

            switch (applied.Crossing)
            {
                case ThresholdCrossing.BecameLow when !posting.ActiveAlerts.ContainsKey(variant.VariantId):
                    var alert = StockAlert.Trigger(posting.BranchId, variant.VariantId, plan.EffectiveThreshold!.Value, applied.BalanceAfter, now);
                    store.Add(alert);
                    posting.ActiveAlerts[variant.VariantId] = alert;
                    low.Add(new StockLow(posting.BranchId, variant.VariantId, variant.Sku, applied.BalanceAfter, plan.EffectiveThreshold.Value));
                    break;
                case ThresholdCrossing.Replenished when posting.ActiveAlerts.Remove(variant.VariantId, out var active):
                    active.Clear(now);
                    replenished.Add(new StockReplenished(posting.BranchId, variant.VariantId, variant.Sku, applied.BalanceAfter, plan.EffectiveThreshold!.Value));
                    break;
            }

            if (posting.OfflineOrigin && !variant.AllowNegativeStock && applied.NegativeShortfall > 0)
            {
                var saleId = plan.Intent.SourceType == "SALE" ? plan.Intent.SourceId : null;
                var discrepancy = StockDiscrepancy.Open(posting.BranchId, variant.VariantId, saleId, applied.NegativeShortfall);
                store.Add(discrepancy);
                negatives.Add(new StockNegativeDetected(posting.BranchId, variant.VariantId, variant.Sku, saleId, applied.BalanceAfter, applied.NegativeShortfall, discrepancy.Id));
            }
        }

        await store.SaveChangesAsync(cancellationToken);

        foreach (var plan in posting.Movements)
        {
            var movement = plan.Movement;
            await events.PublishAsync(
                new StockMovementRecorded(
                    movement.Id,
                    movement.BranchId,
                    movement.VariantId,
                    plan.Variant.Sku,
                    ToWire(movement.Type),
                    movement.Quantity,
                    movement.UnitCost,
                    movement.BalanceAfter,
                    movement.SourceType,
                    movement.SourceId,
                    movement.ReasonCode,
                    movement.OfflineOrigin),
                posting.BranchId,
                cancellationToken);
        }

        foreach (var stockLow in low)
        {
            await events.PublishAsync(stockLow, posting.BranchId, cancellationToken);
        }

        foreach (var stockReplenished in replenished)
        {
            await events.PublishAsync(stockReplenished, posting.BranchId, cancellationToken);
        }

        foreach (var negative in negatives)
        {
            await events.PublishAsync(negative, posting.BranchId, cancellationToken);
        }
    }

    /// <summary>UPPER_SNAKE name of a movement type (<c>SALE_VOID</c>).</summary>
    /// <param name="type">The movement type.</param>
    /// <returns>The wire name.</returns>
    public static string ToWire(MovementType type) =>
        string.Concat(type.ToString().Select((character, index) => index > 0 && char.IsUpper(character) ? "_" + character : character.ToString())).ToUpperInvariant();
}
