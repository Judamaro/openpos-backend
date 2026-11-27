// SPDX-License-Identifier: AGPL-3.0-or-later
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Pagination;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Inventory.Application.Abstractions;
using OpenPos.Modules.Inventory.Application.Ledger;
using OpenPos.Modules.Inventory.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Inventory.Application.Adjustments;

public sealed record AdjustmentLineInput(Guid VariantId, decimal QuantityDelta, decimal? UnitCost);

/// <summary>POST /stock-adjustments: a DRAFT, or POSTED atomically when <c>Post</c> is true. Posting above the value threshold needs approval.</summary>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record CreateStockAdjustmentCommand(
    Guid? Id,
    Guid? BranchId,
    string? ReasonCode,
    string? Note,
    IReadOnlyList<AdjustmentLineInput> Lines,
    bool Post,
    string? IdempotencyKey) : ICommand<StockAdjustmentDto>, IIdempotentCommand;

[Audited(PermissionCodes.InventoryAdjust)]
public sealed record PostStockAdjustmentCommand(Guid Id) : ICommand<StockAdjustmentDto>;

/// <summary>Creates and posts the inverse adjustment that references the original; the original becomes REVERSED.</summary>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record ReverseStockAdjustmentCommand(Guid Id, string? Note) : ICommand<StockAdjustmentDto>;

public sealed record GetStockAdjustmentQuery(Guid Id) : IQuery<StockAdjustmentDto>;

public sealed record ListStockAdjustmentsQuery(Guid? BranchId, string? Status, int? Limit, string? Cursor) : IQuery<CursorPage<StockAdjustmentDto>>;

public sealed record ListAdjustmentReasonsQuery : IQuery<IReadOnlyList<AdjustmentReasonDto>>;

public sealed class CreateStockAdjustmentCommandValidator : AbstractValidator<CreateStockAdjustmentCommand>
{
    public const int MaxLines = 500;

    public CreateStockAdjustmentCommandValidator()
    {
        RuleFor(x => x.Lines).Must(l => l is { Count: > 0 and <= MaxLines }).WithMessage($"between 1 and {MaxLines} lines are required");
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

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
    public async Task<Result<StockAdjustmentDto>> Handle(GetStockAdjustmentQuery query, CancellationToken cancellationToken) =>
        await queries.GetAdjustmentAsync(query.Id, cancellationToken) is { } dto ? dto : Error.NotFound("Adjustment not found");

    public async Task<Result<CursorPage<StockAdjustmentDto>>> Handle(ListStockAdjustmentsQuery query, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(query.BranchId, actor);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        return await queries.ListAdjustmentsAsync(branch.Value, query.Status, PageLimits.Normalize(query.Limit), query.Cursor, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<AdjustmentReasonDto>>> Handle(ListAdjustmentReasonsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<AdjustmentReasonDto>>.Success(await queries.ListReasonsAsync(cancellationToken));

    public async Task<Result<StockAdjustmentDto>> Handle(CreateStockAdjustmentCommand command, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(command.BranchId, actor);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        if (string.IsNullOrWhiteSpace(command.ReasonCode))
        {
            return Error.From(ErrorCodes.ReasonRequired, detail: "reason_code is required");
        }

        var reason = await reasons.GetAsync(command.ReasonCode.Trim().ToUpperInvariant(), cancellationToken);
        if (reason is not { IsActive: true })
        {
            return Error.Validation("reason_code", $"unknown or inactive reason '{command.ReasonCode}'", "unknown_reason");
        }

        if (command.Id is { } requestedId && await adjustments.ExistsAsync(requestedId, cancellationToken))
        {
            return Error.Validation("id", "is already in use", "id_taken");
        }

        var variants = await poster.LoadVariantsAsync(command.Lines.Select(l => l.VariantId), cancellationToken);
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
            [.. command.Lines.Select(l => new AdjustmentLineDraft(l.VariantId, l.QuantityDelta, l.UnitCost))]);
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

    public async Task<Result<StockAdjustmentDto>> Handle(PostStockAdjustmentCommand command, CancellationToken cancellationToken)
    {
        var adjustment = await adjustments.GetAsync(command.Id, cancellationToken);
        if (adjustment is null)
        {
            return Error.NotFound("Adjustment not found");
        }

        if (adjustment.Status != AdjustmentStatus.Draft)
        {
            return Error.From(ErrorCodes.InvalidState, detail: $"the adjustment is {adjustment.Status.ToString().ToUpperInvariant()}, not DRAFT");
        }

        var variants = await poster.LoadVariantsAsync(adjustment.Lines.Select(l => l.VariantId), cancellationToken);
        if (variants.IsFailure)
        {
            return variants.Error;
        }

        var posted = await poster.PostAsync(adjustment, null, "inventory.adjustment.posted", cancellationToken);
        return posted.IsFailure ? posted.Error : (await queries.GetAdjustmentAsync(adjustment.Id, cancellationToken))!;
    }

    public async Task<Result<StockAdjustmentDto>> Handle(ReverseStockAdjustmentCommand command, CancellationToken cancellationToken)
    {
        var original = await adjustments.GetAsync(command.Id, cancellationToken);
        if (original is null)
        {
            return Error.NotFound("Adjustment not found");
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
