// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Counts;

/// <summary>Handlers of the physical count commands and queries (INV-04).</summary>
/// <param name="counts">Count repository.</param>
/// <param name="queries">Read side.</param>
/// <param name="store">Persistence port of the ledger.</param>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
/// <param name="loader">Loads and checks the variants a count names.</param>
/// <param name="branches">Checks that the branch exists and is active.</param>
/// <param name="poster">Posts counts atomically.</param>
/// <param name="permissions">Evaluates the blind-count permission.</param>
/// <param name="actor">The current caller.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
internal sealed class StockCountHandlers(
    IStockCountRepository counts,
    IStockCountQueries queries,
    IStockLedgerStore store,
    ICatalogReader catalog,
    TrackedVariantLoader loader,
    BranchGate branches,
    CountPoster poster,
    IPermissionEvaluator permissions,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit) :
    IQueryHandler<GetStockCountQuery, StockCountDto>,
    IQueryHandler<ListStockCountsQuery, CursorPage<StockCountDto>>,
    ICommandHandler<CreateStockCountCommand, StockCountDto>,
    ICommandHandler<RecordCountLinesCommand, RecordedCountLinesDto>,
    ICommandHandler<SubmitStockCountCommand, StockCountDto>,
    ICommandHandler<ReopenStockCountCommand, StockCountDto>,
    ICommandHandler<CancelStockCountCommand, StockCountDto>,
    ICommandHandler<PostStockCountCommand, StockCountDto>
{
    /// <summary>The most items one PUT /lines accepts.</summary>
    public const int MaxItems = 500;

    /// <summary>The most variants a PARTIAL count can name when it is created.</summary>
    public const int MaxPartialVariants = 5000;

    /// <inheritdoc />
    public Task<Result<StockCountDto>> Handle(GetStockCountQuery query, CancellationToken cancellationToken) =>
        queries.GetAsync(query.Id, DetailFilter(query.OnlyDifferences, query.Limit, query.Cursor, query.Sort), cancellationToken);

    /// <inheritdoc />
    public async Task<Result<CursorPage<StockCountDto>>> Handle(ListStockCountsQuery query, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(query.BranchId, actor);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        var status = string.IsNullOrWhiteSpace(query.Status) ? null : query.Status.Trim().ToUpperInvariant();
        return await queries.ListAsync(branch.Value, status, permissions.Has(PermissionCodes.InventoryCountApprove), PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<StockCountDto>> Handle(CreateStockCountCommand command, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(command.BranchId, actor);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        if (!WireEnum.TryParse<CountScope>(command.Scope, out var scope))
        {
            return StockCountErrors.InvalidScope();
        }

        var active = await branches.RequireActiveAsync(branch.Value, "branch_id", cancellationToken);
        if (active.IsFailure)
        {
            return active.Error;
        }

        if (await counts.HasCountInProgressAsync(branch.Value, cancellationToken))
        {
            return StockCountErrors.AlreadyOpen();
        }

        IReadOnlyList<Guid> variantIds;
        if (scope == CountScope.Full)
        {
            var withStock = await counts.VariantIdsWithStockAsync(branch.Value, cancellationToken);
            var known = await catalog.GetVariantsAsync(withStock, cancellationToken);
            variantIds = [.. withStock.Where(id => known.TryGetValue(id, out var variant) && variant is { IsDeleted: false, TrackStock: true })];
        }
        else
        {
            var requested = command.VariantIds ?? [];
            if (requested.Count > MaxPartialVariants)
            {
                return StockCountErrors.TooManyVariants(MaxPartialVariants);
            }

            var loaded = await loader.LoadAsync(requested, cancellationToken);
            if (loaded.IsFailure)
            {
                return loaded.Error;
            }

            variantIds = requested;
        }

        var number = await counts.NextNumberAsync(branch.Value, cancellationToken);
        var created = StockCount.Create(Guid.CreateVersion7(), branch.Value, number, scope, command.Note, variantIds);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var count = created.Value;
        counts.Add(count);
        await store.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "inventory.count.created",
                "stock_count",
                count.Id.ToString(),
                After: new { number = StockCount.Format(number), count.BranchId, scope = scope.ToString().ToUpperInvariant(), lines = count.Lines.Count },
                BranchId: count.BranchId),
            cancellationToken);
        return await queries.GetAsync(count.Id, DetailFilter(false, null, null, null), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<RecordedCountLinesDto>> Handle(RecordCountLinesCommand command, CancellationToken cancellationToken)
    {
        var items = command.Items ?? [];
        if (items.Count is 0 or > MaxItems)
        {
            return StockCountErrors.ItemsOutOfRange(MaxItems);
        }

        if (!WireEnum.TryParse<CountMode>(command.Mode, out var mode))
        {
            return StockCountErrors.InvalidMode();
        }

        var count = await counts.GetForUpdateAsync(command.Id, cancellationToken);
        if (count is null)
        {
            return StockCountErrors.NotFound();
        }

        if (count.Status != CountStatus.Open)
        {
            return StockCountErrors.NotEditable("record quantities in", count.Status);
        }

        var resolved = await ResolveVariantsAsync(items, cancellationToken);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        var variantIds = resolved.Value;
        var variants = await loader.LoadAsync(variantIds, cancellationToken);
        if (variants.IsFailure)
        {
            return variants.Error;
        }

        // The on_hand snapshot is read under the row lock, so a sale cannot commit between the snapshot and this count becoming visible.
        var levels = await store.LockLevelsAsync(count.BranchId, variantIds, cancellationToken);
        var now = clock.UtcNow;
        for (var index = 0; index < items.Count; index++)
        {
            var variant = variants.Value[variantIds[index]];
            var recorded = count.Record(variant.VariantId, mode, items[index].Quantity, variant.SellBy == SellBy.Unit, levels[variant.VariantId].OnHand, actor.UserId, now);
            if (recorded.IsFailure)
            {
                store.DiscardChanges();
                return recorded.Error.WithDetail($"items[{index}] ({variant.Sku}): {recorded.Error.Detail}");
            }
        }

        await store.SaveChangesAsync(cancellationToken);
        var canSee = permissions.Has(PermissionCodes.InventoryCountApprove);
        var updated = count.Lines
            .Where(line => variantIds.Contains(line.VariantId))
            .OrderBy(line => line.LineNo)
            .Select(line => ToDto(line, variants.Value[line.VariantId], canSee))
            .ToList();
        return new RecordedCountLinesDto(updated);
    }

    /// <inheritdoc />
    public async Task<Result<StockCountDto>> Handle(SubmitStockCountCommand command, CancellationToken cancellationToken)
    {
        var policy = UncountedPolicy.Ignore;
        if (!string.IsNullOrWhiteSpace(command.Uncounted) && !WireEnum.TryParse(command.Uncounted, out policy))
        {
            return StockCountErrors.InvalidUncountedPolicy();
        }

        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var count = loaded.Value;
        var onHand = new Dictionary<Guid, decimal>();
        if (policy == UncountedPolicy.Zero && count.Status == CountStatus.Open)
        {
            var levels = await store.LockLevelsAsync(count.BranchId, [.. count.UncountedLines().Select(line => line.VariantId)], cancellationToken);
            onHand = levels.ToDictionary(entry => entry.Key, entry => entry.Value.OnHand);
        }

        var submitted = count.Submit(policy, onHand, actor.UserId, clock.UtcNow);
        if (submitted.IsFailure)
        {
            return submitted.Error;
        }

        return await SaveAndDescribeAsync(count, "inventory.count.submitted", new { uncounted = policy.ToString().ToUpperInvariant() }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<StockCountDto>> Handle(ReopenStockCountCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var reopened = loaded.Value.Reopen();
        return reopened.IsFailure ? reopened.Error : await SaveAndDescribeAsync(loaded.Value, "inventory.count.reopened", null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<StockCountDto>> Handle(CancelStockCountCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var cancelled = loaded.Value.Cancel(clock.UtcNow);
        return cancelled.IsFailure ? cancelled.Error : await SaveAndDescribeAsync(loaded.Value, "inventory.count.cancelled", null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<StockCountDto>> Handle(PostStockCountCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var posted = await poster.PostAsync(loaded.Value, cancellationToken);
        return posted.IsFailure ? posted.Error : await queries.GetAsync(command.Id, DetailFilter(false, null, null, null), cancellationToken);
    }

    private CountLinesFilter DetailFilter(bool onlyDifferences, int? limit, string? cursor, string? sort) =>
        new(permissions.Has(PermissionCodes.InventoryCountApprove), onlyDifferences, PageLimits.Normalize(limit), cursor, sort);

    private async Task<Result<StockCount>> LoadAsync(Guid id, int? expectedVersion, CancellationToken cancellationToken)
    {
        var count = await counts.GetForUpdateAsync(id, cancellationToken);
        if (count is null)
        {
            return StockCountErrors.NotFound();
        }

        if (expectedVersion is { } version)
        {
            var check = count.EnsureVersion(version);
            if (check.IsFailure)
            {
                return check.Error;
            }
        }

        return count;
    }

    private async Task<Result<StockCountDto>> SaveAndDescribeAsync(StockCount count, string action, object? extra, CancellationToken cancellationToken)
    {
        await store.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                action,
                "stock_count",
                count.Id.ToString(),
                After: new { number = StockCount.Format(count.Number), count.BranchId, status = count.Status.ToString().ToUpperInvariant(), extra },
                BranchId: count.BranchId),
            cancellationToken);
        return await queries.GetAsync(count.Id, DetailFilter(false, null, null, null), cancellationToken);
    }

    /// <summary>Resolves every item to a variant id: by id as sent, by code through the Catalog contract (barcode, then SKU).</summary>
    private async Task<Result<IReadOnlyList<Guid>>> ResolveVariantsAsync(IReadOnlyList<CountItemInput> items, CancellationToken cancellationToken)
    {
        var ids = new List<Guid>(items.Count);
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var hasCode = !string.IsNullOrWhiteSpace(item.Code);
            if ((item.VariantId is not null) == hasCode)
            {
                return StockCountErrors.ItemNeedsVariantOrCode(index);
            }

            if (item.VariantId is { } byId)
            {
                ids.Add(byId);
                continue;
            }

            var outcome = await catalog.FindByCodeAsync(item.Code!.Trim(), cancellationToken);
            if (outcome.CodeAmbiguous)
            {
                return Error.From(ErrorCodes.CodeAmbiguous, detail: $"items[{index}]: the code {item.Code} is a barcode of one item and the SKU of another");
            }

            if (outcome.Match is null)
            {
                return Error.From(ErrorCodes.CodeNotFound, detail: $"items[{index}]: no active item matches {item.Code}");
            }

            ids.Add(outcome.Match.Variant.VariantId);
        }

        return Result<IReadOnlyList<Guid>>.Success(ids);
    }

    private static StockCountLineDto ToDto(StockCountLine line, SellableVariant variant, bool canSeeExpected) =>
        new(
            line.Id,
            line.LineNo,
            line.VariantId,
            variant.Sku,
            variant.DisplayName,
            canSeeExpected ? line.ExpectedQuantity : null,
            line.CountedQuantity,
            line.CountedAt,
            line.CountedBy,
            canSeeExpected ? line.EffectiveDifference : null,
            line.UnitCostAtPost,
            line.MovementId);
}
