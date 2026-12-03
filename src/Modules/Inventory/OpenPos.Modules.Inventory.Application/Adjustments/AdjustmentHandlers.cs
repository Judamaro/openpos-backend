// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Adjustments;

/// <summary>Handlers of the stock adjustment commands and queries (INV-01).</summary>
/// <param name="adjustments">Adjustment repository.</param>
/// <param name="reasons">Adjustment reason repository.</param>
/// <param name="store">Persistence port of the ledger.</param>
/// <param name="queries">Read side.</param>
/// <param name="poster">Posts adjustments atomically.</param>
/// <param name="actor">The current caller.</param>
/// <param name="audit">Audit log.</param>
internal sealed class AdjustmentHandlers(
    IAdjustmentRepository adjustments,
    IAdjustmentReasonRepository reasons,
    IStockLedgerStore store,
    IInventoryQueries queries,
    AdjustmentPoster poster,
    ICurrentActor actor,
    IAuditLog audit) :
    IQueryHandler<GetStockAdjustmentQuery, StockAdjustmentDto>,
    IQueryHandler<ListStockAdjustmentsQuery, CursorPage<StockAdjustmentDto>>,
    IQueryHandler<ListAdjustmentReasonsQuery, IReadOnlyList<AdjustmentReasonDto>>,
    ICommandHandler<CreateStockAdjustmentCommand, StockAdjustmentDto>,
    ICommandHandler<PostStockAdjustmentCommand, StockAdjustmentDto>,
    ICommandHandler<ReverseStockAdjustmentCommand, StockAdjustmentDto>
{
    /// <inheritdoc />
    public async Task<Result<StockAdjustmentDto>> Handle(GetStockAdjustmentQuery query, CancellationToken cancellationToken) =>
        await queries.GetAdjustmentAsync(query.Id, cancellationToken) is { } dto ? dto : StockAdjustmentErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<CursorPage<StockAdjustmentDto>>> Handle(ListStockAdjustmentsQuery query, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(query.BranchId, actor);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        return await queries.ListAdjustmentsAsync(branch.Value, query.Status, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<AdjustmentReasonDto>>> Handle(ListAdjustmentReasonsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<AdjustmentReasonDto>>.Success(await queries.ListReasonsAsync(cancellationToken));

    /// <inheritdoc />
    public async Task<Result<StockAdjustmentDto>> Handle(CreateStockAdjustmentCommand command, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(command.BranchId, actor);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        if (string.IsNullOrWhiteSpace(command.ReasonCode))
        {
            return StockAdjustmentErrors.ReasonCodeRequired();
        }

        var reason = await reasons.GetAsync(command.ReasonCode.Trim().ToUpperInvariant(), cancellationToken);
        if (reason is not { IsActive: true })
        {
            return StockAdjustmentErrors.UnknownReason(command.ReasonCode);
        }

        if (command.Id is { } requestedId && await adjustments.ExistsAsync(requestedId, cancellationToken))
        {
            return StockAdjustmentErrors.IdTaken();
        }

        var variants = await poster.LoadVariantsAsync(command.Lines.Select(line => line.VariantId), cancellationToken);
        if (variants.IsFailure)
        {
            return variants.Error;
        }

        var number = await adjustments.NextNumberAsync(branch.Value, cancellationToken);
        var created = StockAdjustment.Create(
            command.Id,
            branch.Value,
            number,
            reason,
            command.Note,
            [.. command.Lines.Select(line => new AdjustmentLineDraft(line.VariantId, line.QuantityDelta, line.UnitCost))]);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var adjustment = created.Value;
        adjustments.Add(adjustment);

        if (command.Post)
        {
            var posted = await poster.PostAsync(adjustment, null, "inventory.adjustment.posted", cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }
        else
        {
            await store.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(
                new AuditEntry(
                    "inventory.adjustment.created",
                    "stock_adjustment",
                    adjustment.Id.ToString(),
                    After: new { number = StockAdjustment.Format(number), adjustment.BranchId, adjustment.ReasonCode, lines = adjustment.Lines.Count },
                    BranchId: adjustment.BranchId),
                cancellationToken);
        }

        return (await queries.GetAdjustmentAsync(adjustment.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<StockAdjustmentDto>> Handle(PostStockAdjustmentCommand command, CancellationToken cancellationToken)
    {
        var adjustment = await adjustments.GetAsync(command.Id, cancellationToken);
        if (adjustment is null)
        {
            return StockAdjustmentErrors.NotFound();
        }

        if (adjustment.Status != AdjustmentStatus.Draft)
        {
            return StockAdjustmentErrors.NotDraft(adjustment.Status);
        }

        var variants = await poster.LoadVariantsAsync(adjustment.Lines.Select(line => line.VariantId), cancellationToken);
        if (variants.IsFailure)
        {
            return variants.Error;
        }

        var posted = await poster.PostAsync(adjustment, null, "inventory.adjustment.posted", cancellationToken);
        return posted.IsFailure ? posted.Error : (await queries.GetAdjustmentAsync(adjustment.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<StockAdjustmentDto>> Handle(ReverseStockAdjustmentCommand command, CancellationToken cancellationToken)
    {
        var original = await adjustments.GetAsync(command.Id, cancellationToken);
        if (original is null)
        {
            return StockAdjustmentErrors.NotFound();
        }

        var number = await adjustments.NextNumberAsync(original.BranchId, cancellationToken);
        var reversal = StockAdjustment.CreateReversal(original, null, number, command.Note);
        if (reversal.IsFailure)
        {
            return reversal.Error;
        }

        adjustments.Add(reversal.Value);
        var posted = await poster.PostAsync(reversal.Value, original, "inventory.adjustment.reversed", cancellationToken);
        return posted.IsFailure ? posted.Error : (await queries.GetAdjustmentAsync(reversal.Value.Id, cancellationToken))!;
    }
}
