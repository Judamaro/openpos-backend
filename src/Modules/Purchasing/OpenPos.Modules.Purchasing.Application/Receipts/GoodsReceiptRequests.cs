// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Receipts;

/// <summary>One requested line of a goods receipt: <paramref name="PoLineId"/> for a receipt against an order, <paramref name="VariantId"/> for a direct one.</summary>
/// <param name="PoLineId">The purchase order line received.</param>
/// <param name="VariantId">The variant received (direct receipts).</param>
/// <param name="Quantity">Quantity received (zero or more).</param>
/// <param name="UnitCost">Net unit cost; null uses the cost of the order line, or for a direct receipt the last cost of the supplier, else the catalog cost.</param>
public sealed record ReceiptLineInput(Guid? PoLineId, Guid? VariantId, decimal Quantity, decimal? UnitCost);

/// <summary>POST /goods-receipts: creates a DRAFT receipt against an order, or a direct one (it needs <c>purchasing.receipts.direct</c>).</summary>
/// <param name="PurchaseOrderId">The purchase order; null for a direct receipt.</param>
/// <param name="SupplierId">The supplier of a direct receipt.</param>
/// <param name="BranchId">Branch of a direct receipt; defaults to the branch of the token.</param>
/// <param name="SupplierInvoiceNumber">Number of the supplier's invoice (up to 40 characters).</param>
/// <param name="ReceivedAt">Instant the goods arrived; defaults to now.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="Lines">Lines; for a receipt against an order, omitted lines default to everything still pending at the cost of the order.</param>
public sealed record CreateGoodsReceiptCommand(
    Guid? PurchaseOrderId,
    Guid? SupplierId,
    Guid? BranchId,
    string? SupplierInvoiceNumber,
    DateTimeOffset? ReceivedAt,
    string? Note,
    IReadOnlyList<ReceiptLineInput>? Lines) : ICommand<GoodsReceiptDto>;

/// <summary>PUT /goods-receipts/{id}/lines: replaces the lines of a DRAFT receipt.</summary>
/// <param name="Id">Identifier of the receipt.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>.</param>
/// <param name="Lines">The new lines.</param>
public sealed record ReplaceReceiptLinesCommand(Guid Id, int ExpectedVersion, IReadOnlyList<ReceiptLineInput>? Lines) : ICommand<GoodsReceiptDto>;

/// <summary>POST /goods-receipts/{id}/post: the goods enter the stock, the order and the supplier cost are updated, all in one transaction.</summary>
/// <param name="Id">Identifier of the receipt.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
/// <param name="IdempotencyKey">Idempotency key of the request; a retry returns the original response.</param>
[Audited(PermissionCodes.PurchasingReceiptsPost)]
[Audited(PermissionCodes.PurchasingReceiptsOverReceive)]
public sealed record PostGoodsReceiptCommand(Guid Id, int? ExpectedVersion, string? IdempotencyKey = null) : ICommand<GoodsReceiptDto>, IIdempotentCommand;

/// <summary>POST /goods-receipts/{id}/cancel: abandons a DRAFT receipt.</summary>
/// <param name="Id">Identifier of the receipt.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
public sealed record CancelGoodsReceiptCommand(Guid Id, int? ExpectedVersion) : ICommand<GoodsReceiptDto>;

/// <summary>GET /goods-receipts/{id}.</summary>
/// <param name="Id">Identifier of the receipt.</param>
public sealed record GetGoodsReceiptQuery(Guid Id) : IQuery<GoodsReceiptDto>;

/// <summary>GET /goods-receipts.</summary>
/// <param name="SupplierId">Optional supplier filter.</param>
/// <param name="PurchaseOrderId">Optional purchase order filter.</param>
/// <param name="Status">Optional status filter (DRAFT, POSTED or CANCELLED).</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value, or null for the default order.</param>
public sealed record ListGoodsReceiptsQuery(Guid? SupplierId, Guid? PurchaseOrderId, string? Status, int? Limit, string? Cursor, string? Sort) : IQuery<CursorPage<GoodsReceiptDto>>;
