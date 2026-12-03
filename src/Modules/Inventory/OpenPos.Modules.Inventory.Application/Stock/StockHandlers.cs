// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Stock;

/// <summary>Handlers of the stock level, alert, discrepancy and settings requests (INV-01..03).</summary>
/// <param name="queries">Read side.</param>
/// <param name="store">Persistence port of the ledger.</param>
/// <param name="alertRepository">Alert repository.</param>
/// <param name="discrepancyRepository">Discrepancy repository.</param>
/// <param name="settingsStore">Inventory settings store.</param>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
/// <param name="events">Outbox publisher.</param>
/// <param name="audit">Audit log.</param>
/// <param name="actor">The current caller.</param>
/// <param name="clock">Source of the current instant.</param>
internal sealed class StockHandlers(
    IInventoryQueries queries,
    IStockLedgerStore store,
    IStockAlertRepository alertRepository,
    IStockDiscrepancyRepository discrepancyRepository,
    IInventorySettingsStore settingsStore,
    ICatalogReader catalog,
    IEventBus events,
    IAuditLog audit,
    ICurrentActor actor,
    IClock clock) :
    IQueryHandler<ListStockQuery, CursorPage<StockLevelDto>>,
    IQueryHandler<ListStockMovementsQuery, CursorPage<StockMovementDto>>,
    IQueryHandler<ReorderSuggestionsQuery, IReadOnlyList<ReorderSuggestionDto>>,
    IQueryHandler<ListStockAlertsQuery, CursorPage<StockAlertDto>>,
    IQueryHandler<ListStockDiscrepanciesQuery, CursorPage<StockDiscrepancyDto>>,
    IQueryHandler<GetInventorySettingsQuery, InventorySettingsDto>,
    ICommandHandler<DismissStockAlertCommand, StockAlertDto>,
    ICommandHandler<ResolveStockDiscrepancyCommand, StockDiscrepancyDto>,
    ICommandHandler<SetStockThresholdCommand, StockLevelDto>,
    ICommandHandler<UpdateInventorySettingsCommand, InventorySettingsDto>
{
    /// <inheritdoc />
    public async Task<Result<CursorPage<StockLevelDto>>> Handle(ListStockQuery query, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(query.BranchId, actor);
        return branch.IsFailure
            ? branch.Error
            : await queries.ListStockAsync(new StockListFilter(branch.Value, query.LowOnly, query.Q, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<CursorPage<StockMovementDto>>> Handle(ListStockMovementsQuery query, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(query.BranchId, actor);
        return branch.IsFailure
            ? branch.Error
            : await queries.ListMovementsAsync(branch.Value, query.VariantId, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ReorderSuggestionDto>>> Handle(ReorderSuggestionsQuery query, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(query.BranchId, actor);
        return branch.IsFailure
            ? branch.Error
            : Result<IReadOnlyList<ReorderSuggestionDto>>.Success(await queries.ReorderSuggestionsAsync(branch.Value, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<Result<CursorPage<StockAlertDto>>> Handle(ListStockAlertsQuery query, CancellationToken cancellationToken) =>
        await queries.ListAlertsAsync(query.BranchId ?? actor.BranchId, NormalizeStatus(query.Status), PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);

    /// <inheritdoc />
    public async Task<Result<CursorPage<StockDiscrepancyDto>>> Handle(ListStockDiscrepanciesQuery query, CancellationToken cancellationToken) =>
        await queries.ListDiscrepanciesAsync(query.BranchId ?? actor.BranchId, NormalizeStatus(query.Status), PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);

    /// <inheritdoc />
    public async Task<Result<InventorySettingsDto>> Handle(GetInventorySettingsQuery query, CancellationToken cancellationToken) =>
        InventorySettingsDto.From(await settingsStore.GetAsync(cancellationToken));

    /// <inheritdoc />
    public async Task<Result<StockAlertDto>> Handle(DismissStockAlertCommand command, CancellationToken cancellationToken)
    {
        var alert = await alertRepository.GetAsync(command.Id, cancellationToken);
        if (alert is null)
        {
            return StockAlertErrors.NotFound();
        }

        var dismissed = alert.Dismiss(actor.UserId, clock.UtcNow);
        if (dismissed.IsFailure)
        {
            return dismissed.Error;
        }

        await store.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("inventory.alert.dismissed", "stock_alert", alert.Id.ToString(), BranchId: alert.BranchId), cancellationToken);
        return (await queries.GetAlertAsync(alert.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<StockDiscrepancyDto>> Handle(ResolveStockDiscrepancyCommand command, CancellationToken cancellationToken)
    {
        var discrepancy = await discrepancyRepository.GetAsync(command.Id, cancellationToken);
        if (discrepancy is null)
        {
            return StockDiscrepancyErrors.NotFound();
        }

        var resolved = discrepancy.Resolve(actor.UserId, command.Note, clock.UtcNow);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        await store.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "inventory.discrepancy.resolved",
                "stock_discrepancy",
                discrepancy.Id.ToString(),
                After: new { discrepancy.SaleId, discrepancy.VariantId, discrepancy.QuantityShort, note = discrepancy.ResolutionNote },
                BranchId: discrepancy.BranchId),
            cancellationToken);
        return (await queries.GetDiscrepancyAsync(discrepancy.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<StockLevelDto>> Handle(SetStockThresholdCommand command, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(command.BranchId, actor);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        var variant = await catalog.GetVariantAsync(command.VariantId, cancellationToken);
        if (variant is null || variant.IsDeleted)
        {
            return StockLevelErrors.VariantNotFound();
        }

        if (!variant.TrackStock)
        {
            return StockLevelErrors.NotTracked(variant.Sku);
        }

        var levels = await store.LockLevelsAsync(branch.Value, [variant.VariantId], cancellationToken);
        var level = levels[variant.VariantId];
        var version = level.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var now = clock.UtcNow;
        var set = level.SetThresholdOverride(command.Threshold, now);
        if (set.IsFailure)
        {
            return set.Error;
        }

        // Re-evaluate the alert against the new effective threshold (a change of threshold is not a "crossing" by a movement).
        var effective = StockLevel.EffectiveThreshold(level.LowStockThreshold, variant.LowStockThreshold);
        var active = (await store.GetActiveAlertsAsync(branch.Value, [variant.VariantId], cancellationToken)).GetValueOrDefault(variant.VariantId);
        StockLow? low = null;
        StockReplenished? replenished = null;
        if (effective is null)
        {
            active?.Clear(now);
        }
        else if (level.OnHand <= effective && active is null)
        {
            var alert = StockAlert.Trigger(branch.Value, variant.VariantId, effective.Value, level.OnHand, now);
            store.Add(alert);
            low = new StockLow(branch.Value, variant.VariantId, variant.Sku, level.OnHand, effective.Value);
        }
        else if (level.OnHand > effective && active is not null)
        {
            active.Clear(now);
            replenished = new StockReplenished(branch.Value, variant.VariantId, variant.Sku, level.OnHand, effective.Value);
        }

        await store.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("inventory.threshold.updated", "stock_level", $"{branch.Value}/{variant.VariantId}", After: new { threshold = command.Threshold }, BranchId: branch.Value),
            cancellationToken);

        if (low is not null)
        {
            await events.PublishAsync(low, branch.Value, cancellationToken);
        }

        if (replenished is not null)
        {
            await events.PublishAsync(replenished, branch.Value, cancellationToken);
        }

        return (await queries.GetLevelAsync(branch.Value, variant.VariantId, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<InventorySettingsDto>> Handle(UpdateInventorySettingsCommand command, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var version = settings.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var updated = settings.SetApprovalThreshold(command.AdjustmentApprovalThreshold, actor.UserId, clock.UtcNow);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        var saved = await settingsStore.SaveAsync(settings, command.ExpectedVersion, cancellationToken);
        if (!saved)
        {
            return Error.From(ErrorCodes.VersionMismatch, detail: "The settings changed meanwhile");
        }

        await audit.RecordAsync(
            new AuditEntry("inventory.settings.updated", "inventory_settings", "1", After: new { adjustment_approval_threshold = settings.AdjustmentApprovalThreshold }),
            cancellationToken);
        return new InventorySettingsDto(settings.AdjustmentApprovalThreshold, command.ExpectedVersion + 1);
    }

    private static string? NormalizeStatus(string? status) => string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToUpperInvariant();
}
