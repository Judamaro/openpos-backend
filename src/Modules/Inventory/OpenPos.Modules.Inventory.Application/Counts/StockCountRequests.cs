// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Counts;

/// <summary>One item of the body of PUT /stock-counts/{id}/lines: a variant by id or by scanned/typed code, and the quantity.</summary>
/// <param name="VariantId">The variant, when sent by id.</param>
/// <param name="Code">Barcode or SKU, when sent by code.</param>
/// <param name="Quantity">The quantity to record.</param>
public sealed record CountItemInput(Guid? VariantId, string? Code, decimal Quantity);

/// <summary>POST /stock-counts: opens a FULL or PARTIAL count in a branch; at most one OPEN or SUBMITTED count per branch.</summary>
/// <param name="BranchId">Branch to count; defaults to the branch of the token.</param>
/// <param name="Scope">FULL or PARTIAL.</param>
/// <param name="VariantIds">The variants of a PARTIAL count.</param>
/// <param name="Note">Free-text note.</param>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record CreateStockCountCommand(Guid? BranchId, string? Scope, IReadOnlyList<Guid>? VariantIds, string? Note) : ICommand<StockCountDto>;

/// <summary>PUT /stock-counts/{id}/lines: records quantities (SET replaces, ADD sums) against the on_hand of this instant.</summary>
/// <param name="Id">Identifier of the count.</param>
/// <param name="Mode">SET or ADD.</param>
/// <param name="Items">Up to 500 items.</param>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record RecordCountLinesCommand(Guid Id, string? Mode, IReadOnlyList<CountItemInput>? Items) : ICommand<RecordedCountLinesDto>;

/// <summary>POST /stock-counts/{id}/submit: sends the count to review.</summary>
/// <param name="Id">Identifier of the count.</param>
/// <param name="Uncounted">IGNORE (default) or ZERO.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record SubmitStockCountCommand(Guid Id, string? Uncounted, int? ExpectedVersion) : ICommand<StockCountDto>;

/// <summary>POST /stock-counts/{id}/reopen: returns a SUBMITTED count to OPEN.</summary>
/// <param name="Id">Identifier of the count.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record ReopenStockCountCommand(Guid Id, int? ExpectedVersion) : ICommand<StockCountDto>;

/// <summary>POST /stock-counts/{id}/cancel: abandons an OPEN or SUBMITTED count.</summary>
/// <param name="Id">Identifier of the count.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record CancelStockCountCommand(Guid Id, int? ExpectedVersion) : ICommand<StockCountDto>;

/// <summary>POST /stock-counts/{id}/post: applies the differences as COUNT_ADJUST movements atomically; above the value threshold it needs approval.</summary>
/// <param name="Id">Identifier of the count.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
/// <param name="IdempotencyKey">Idempotency key of the request; a retry returns the original response.</param>
[Audited(PermissionCodes.InventoryAdjust)]
[Audited(PermissionCodes.InventoryCountApprove)]
public sealed record PostStockCountCommand(Guid Id, int? ExpectedVersion, string? IdempotencyKey = null) : ICommand<StockCountDto>, IIdempotentCommand;

/// <summary>Gets one count with a page of its lines.</summary>
/// <param name="Id">Identifier of the count.</param>
/// <param name="OnlyDifferences">Keep only the lines with a difference (<c>filter[difference]=true</c>).</param>
/// <param name="Limit">Requested page size of the lines.</param>
/// <param name="Cursor">Opaque cursor of the previous page of lines.</param>
/// <param name="Sort">The <c>sort</c> query value for the lines, or null for the default order.</param>
public sealed record GetStockCountQuery(Guid Id, bool OnlyDifferences, int? Limit, string? Cursor, string? Sort = null) : IQuery<StockCountDto>;

/// <summary>Lists the counts of a branch, newest first.</summary>
/// <param name="BranchId">Branch to list; defaults to the branch of the token.</param>
/// <param name="Status">Optional status filter.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value (<c>-</c> prefix for descending), or null for the default order.</param>
public sealed record ListStockCountsQuery(Guid? BranchId, string? Status, int? Limit, string? Cursor, string? Sort = null) : IQuery<CursorPage<StockCountDto>>;
