// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Adjustments;

/// <summary>One requested line of a new adjustment.</summary>
/// <param name="VariantId">Variant whose stock changes.</param>
/// <param name="QuantityDelta">Signed quantity change.</param>
/// <param name="UnitCost">Unit cost of an entry, if given.</param>
public sealed record AdjustmentLineInput(Guid VariantId, decimal QuantityDelta, decimal? UnitCost);

/// <summary>POST /stock-adjustments: a DRAFT, or POSTED atomically when <c>Post</c> is true. Posting above the value threshold needs approval.</summary>
/// <param name="Id">Client-chosen identifier, or null to generate one.</param>
/// <param name="BranchId">Branch of the adjustment; defaults to the branch of the token.</param>
/// <param name="ReasonCode">Code of the adjustment reason.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="Lines">Lines of the adjustment.</param>
/// <param name="Post">Whether to post the adjustment right away.</param>
/// <param name="IdempotencyKey">Idempotency key of the request.</param>
[Audited(PermissionCodes.InventoryAdjust)]
[Audited(PermissionCodes.InventoryAdjustApprove)]
public sealed record CreateStockAdjustmentCommand(
    [property: ClientGeneratedId] Guid? Id,
    Guid? BranchId,
    string? ReasonCode,
    string? Note,
    IReadOnlyList<AdjustmentLineInput> Lines,
    bool Post,
    string? IdempotencyKey) : ICommand<StockAdjustmentDto>, IIdempotentCommand;

/// <summary>Posts a DRAFT adjustment atomically with its stock movements.</summary>
/// <param name="Id">Identifier of the adjustment.</param>
/// <param name="IdempotencyKey">Idempotency key of the request; a retry returns the original response.</param>
[Audited(PermissionCodes.InventoryAdjust)]
[Audited(PermissionCodes.InventoryAdjustApprove)]
public sealed record PostStockAdjustmentCommand(Guid Id, string? IdempotencyKey = null) : ICommand<StockAdjustmentDto>, IIdempotentCommand;

/// <summary>Creates and posts the inverse adjustment that references the original; the original becomes REVERSED.</summary>
/// <param name="Id">Identifier of the adjustment to reverse.</param>
/// <param name="Note">Optional note appended to the reversal's.</param>
/// <param name="IdempotencyKey">Idempotency key of the request; a retry returns the original response.</param>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record ReverseStockAdjustmentCommand(Guid Id, string? Note, string? IdempotencyKey = null) : ICommand<StockAdjustmentDto>, IIdempotentCommand;

/// <summary>Gets one adjustment with its lines.</summary>
/// <param name="Id">Identifier of the adjustment.</param>
public sealed record GetStockAdjustmentQuery(Guid Id) : IQuery<StockAdjustmentDto>;

/// <summary>Lists the adjustments of a branch, newest first.</summary>
/// <param name="BranchId">Branch to list; defaults to the branch of the token.</param>
/// <param name="Status">Optional status filter.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value (<c>-</c> prefix for descending), or null for the default order.</param>
public sealed record ListStockAdjustmentsQuery(Guid? BranchId, string? Status, int? Limit, string? Cursor, string? Sort = null) : IQuery<CursorPage<StockAdjustmentDto>>;

/// <summary>Lists the reasons of the adjustment catalog.</summary>
public sealed record ListAdjustmentReasonsQuery : IQuery<IReadOnlyList<AdjustmentReasonDto>>;
