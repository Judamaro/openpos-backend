// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Catalog.Contracts;
using OpenPos.Modules.Inventory.Application.Abstractions;
using OpenPos.Modules.Inventory.Contracts;
using OpenPos.Modules.Inventory.Contracts.Events;
using OpenPos.Modules.Inventory.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Inventory.Application.Ledger;

/// <summary>
/// One requested stock change. For an entry without a cost the engine uses the current average cost (the catalog cost when the average
/// is still zero); exits always leave at the average cost. <paramref name="CorrelationId"/> lets the caller find its planned movement again.
/// </summary>
public sealed record MovementIntent(
    Guid VariantId,
    MovementType Type,
    decimal Quantity,
    decimal? UnitCost,
    string? SourceType,
    Guid? SourceId,
    string? ReasonCode,
    string? Note,
    Guid? CorrelationId = null);

public sealed record PostingRequest(Guid BranchId, bool OfflineOrigin, IReadOnlyList<MovementIntent> Intents);

/// <summary>A movement applied in memory to a locked stock level, waiting for <see cref="StockLedgerEngine.CommitAsync"/>.</summary>
public sealed record PlannedMovement(
    MovementIntent Intent,
    StockMovement Movement,
    AppliedMovement Applied,
    SellableVariant Variant,
    decimal? EffectiveThreshold);

/// <summary>The outcome of <see cref="StockLedgerEngine.PrepareAsync"/>: nothing is persisted yet, so the caller can still reject it (approval, rollback).</summary>
public sealed class StockPosting
{
    internal StockPosting(Guid branchId, bool offlineOrigin, IReadOnlyList<PlannedMovement> movements, Dictionary<Guid, StockAlert> activeAlerts)
    {
        BranchId = branchId;
        OfflineOrigin = offlineOrigin;
        Movements = movements;
        ActiveAlerts = activeAlerts;
    }

    public Guid BranchId { get; }

    public bool OfflineOrigin { get; }

    public IReadOnlyList<PlannedMovement> Movements { get; }

    /// <summary>Σ |quantity| × unit cost of every movement (the value compared with the approval threshold).</summary>
    public decimal TotalValue => Movements.Sum(m => Math.Abs(m.Applied.Quantity) * m.Applied.UnitCost);

    internal Dictionary<Guid, StockAlert> ActiveAlerts { get; }
}

/// <summary>
/// The single place that turns requested stock changes into ledger rows (INV-01, INV-02, INV-03): it locks the stock rows in
/// ascending variant order, lets <see cref="StockLevel"/> apply each movement, then persists movements, alerts and discrepancies and
/// writes the events to the outbox. Used by adjustments, the initial-stock import and the sale contract; it never commits a transaction.
/// </summary>
public sealed class StockLedgerEngine(ICatalogReader catalog, IStockLedgerStore store, IEventBus events, IClock clock, ICurrentActor actor)
{
    /// <summary>Locks the rows and applies every intent in memory. Fails without leaving tracked changes behind.</summary>
    public async Task<Result<StockPosting>> PrepareAsync(PostingRequest request, CancellationToken cancellationToken)
    {
        if (request.Intents.Count == 0)
        {
            return Error.Validation("lines", "at least one line is required", "required");
        }

        var variantIds = request.Intents.Select(i => i.VariantId).Distinct().Order().ToArray();
        var variants = await catalog.GetVariantsAsync(variantIds, cancellationToken);
        foreach (var id in variantIds)
        {
            if (!variants.TryGetValue(id, out var variant))
            {
                return Error.NotFound($"Variant {id} not found");
            }

            if (!variant.TrackStock)
            {
                return Error.From(ErrorCodes.NotTracked, detail: $"{variant.Sku} does not track stock");
            }
        }

        var levels = await store.LockLevelsAsync(request.BranchId, variantIds, cancellationToken);
        var alerts = new Dictionary<Guid, StockAlert>(await store.GetActiveAlertsAsync(request.BranchId, variantIds, cancellationToken));
        var now = clock.UtcNow;

        var planned = new List<PlannedMovement>(request.Intents.Count);
        var shortages = new Dictionary<Guid, (decimal Requested, decimal Available)>();

        // Ascending variant id, stable within a variant: the same order as the row locks.
        foreach (var intent in request.Intents.OrderBy(i => i.VariantId))
        {
            var level = levels[intent.VariantId];
            var variant = variants[intent.VariantId];
            var threshold = StockLevel.EffectiveThreshold(level.LowStockThreshold, variant.LowStockThreshold);
            var cost = intent.UnitCost ?? (level.AvgCost > 0 ? level.AvgCost : variant.Cost);
            var available = level.Available;

            var applied = level.Apply(
                new MovementInput(intent.Type, intent.Quantity, intent.Quantity > 0 ? cost : null, variant.AllowNegativeStock || request.OfflineOrigin, threshold),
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
                .OrderBy(s => s.Key)
                .Select(s => new InsufficientStockItem(s.Key, variants[s.Key].Sku, s.Value.Requested, s.Value.Available))
                .ToList();
            var detail = string.Join("; ", items.Select(i => $"{i.Sku}: requested {i.Requested:0.###}, available {i.Available:0.###}"));
            return Error.From(ErrorCodes.InsufficientStock, detail: detail).WithExtension("variants", items);
        }

        return new StockPosting(request.BranchId, request.OfflineOrigin, planned, alerts);
    }

    /// <summary>Persists the prepared movements with their alerts and discrepancies and publishes the events (same transaction).</summary>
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
            var m = plan.Movement;
            await events.PublishAsync(
                new StockMovementRecorded(
                    m.Id,
                    m.BranchId,
                    m.VariantId,
                    plan.Variant.Sku,
                    ToWire(m.Type),
                    m.Quantity,
                    m.UnitCost,
                    m.BalanceAfter,
                    m.SourceType,
                    m.SourceId,
                    m.ReasonCode,
                    m.OfflineOrigin),
                posting.BranchId,
                cancellationToken);
        }

        foreach (var e in low)
        {
            await events.PublishAsync(e, posting.BranchId, cancellationToken);
        }

        foreach (var e in replenished)
        {
            await events.PublishAsync(e, posting.BranchId, cancellationToken);
        }

        foreach (var e in negatives)
        {
            await events.PublishAsync(e, posting.BranchId, cancellationToken);
        }
    }

    /// <summary>UPPER_SNAKE name of a movement type (<c>SALE_VOID</c>).</summary>
    public static string ToWire(MovementType type) =>
        string.Concat(type.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + c : c.ToString())).ToUpperInvariant();
}
