// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Transfers;

/// <summary>One requested line of a transfer.</summary>
/// <param name="VariantId">Variant that travels.</param>
/// <param name="Quantity">Quantity to send.</param>
public sealed record TransferLineInput(Guid VariantId, decimal Quantity);

/// <summary>What the destination reports for one line.</summary>
/// <param name="LineId">The transfer line.</param>
/// <param name="QuantityReceived">Quantity that arrived.</param>
public sealed record TransferReceiptInput(Guid LineId, decimal QuantityReceived);

/// <summary>POST /stock-transfers: creates a DRAFT transfer between two active branches.</summary>
/// <param name="FromBranchId">Origin branch.</param>
/// <param name="ToBranchId">Destination branch.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="Lines">Lines of the transfer (up to 500; repeated variants are merged).</param>
[Audited(PermissionCodes.InventoryTransferDispatch)]
public sealed record CreateStockTransferCommand(Guid? FromBranchId, Guid? ToBranchId, string? Note, IReadOnlyList<TransferLineInput>? Lines) : ICommand<StockTransferDto>;

/// <summary>PUT /stock-transfers/{id}/lines: replaces the lines of a DRAFT transfer.</summary>
/// <param name="Id">Identifier of the transfer.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>.</param>
/// <param name="Lines">The new lines.</param>
[Audited(PermissionCodes.InventoryTransferDispatch)]
public sealed record ReplaceTransferLinesCommand(Guid Id, int ExpectedVersion, IReadOnlyList<TransferLineInput>? Lines) : ICommand<StockTransferDto>;

/// <summary>POST /stock-transfers/{id}/dispatch: stock leaves the origin at its average cost.</summary>
/// <param name="Id">Identifier of the transfer.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
/// <param name="IdempotencyKey">Idempotency key of the request; a retry returns the original response.</param>
[Audited(PermissionCodes.InventoryTransferDispatch)]
public sealed record DispatchStockTransferCommand(Guid Id, int? ExpectedVersion, string? IdempotencyKey = null) : ICommand<StockTransferDto>, IIdempotentCommand;

/// <summary>POST /stock-transfers/{id}/receive: the destination receives what arrived; omitted lines are received in full.</summary>
/// <param name="Id">Identifier of the transfer.</param>
/// <param name="Lines">What arrived per line; null or empty receives everything.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
/// <param name="IdempotencyKey">Idempotency key of the request; a retry returns the original response.</param>
[Audited(PermissionCodes.InventoryTransferReceive)]
public sealed record ReceiveStockTransferCommand(Guid Id, IReadOnlyList<TransferReceiptInput>? Lines, int? ExpectedVersion, string? IdempotencyKey = null) : ICommand<StockTransferDto>, IIdempotentCommand;

/// <summary>POST /stock-transfers/{id}/cancel: abandons a DRAFT transfer.</summary>
/// <param name="Id">Identifier of the transfer.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
[Audited(PermissionCodes.InventoryTransferDispatch)]
public sealed record CancelStockTransferCommand(Guid Id, int? ExpectedVersion) : ICommand<StockTransferDto>;

/// <summary>Gets one transfer with its lines.</summary>
/// <param name="Id">Identifier of the transfer.</param>
public sealed record GetStockTransferQuery(Guid Id) : IQuery<StockTransferDto>;

/// <summary>Lists transfers, newest first.</summary>
/// <param name="BranchId">Branch involved; defaults to the branch of the token (none: every transfer).</param>
/// <param name="Direction">IN (the branch is the destination) or OUT (the branch is the origin); none: either.</param>
/// <param name="Status">Optional status filter.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value (<c>-</c> prefix for descending), or null for the default order.</param>
public sealed record ListStockTransfersQuery(Guid? BranchId, string? Direction, string? Status, int? Limit, string? Cursor, string? Sort = null) : IQuery<CursorPage<StockTransferDto>>;
