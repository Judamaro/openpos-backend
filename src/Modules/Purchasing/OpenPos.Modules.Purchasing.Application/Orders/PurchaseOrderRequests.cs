// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Orders;

/// <summary>One requested line of a purchase order.</summary>
/// <param name="VariantId">Variant ordered.</param>
/// <param name="QuantityOrdered">Quantity ordered.</param>
/// <param name="UnitCost">Net unit cost; null proposes the last cost of the supplier, else the catalog cost.</param>
public sealed record PurchaseLineInput(Guid VariantId, decimal QuantityOrdered, decimal? UnitCost);

/// <summary>POST /purchase-orders: creates a DRAFT order.</summary>
/// <param name="SupplierId">The supplier (it must be active).</param>
/// <param name="BranchId">Destination branch; defaults to the branch of the token.</param>
/// <param name="ExpectedAt">Expected delivery date.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="Lines">Lines of the order (1 to 500, each variant once).</param>
public sealed record CreatePurchaseOrderCommand(Guid? SupplierId, Guid? BranchId, DateOnly? ExpectedAt, string? Note, IReadOnlyList<PurchaseLineInput>? Lines) : ICommand<PurchaseOrderDto>;

/// <summary>PATCH /purchase-orders/{id}: changes the header of a DRAFT order; a null field stays.</summary>
/// <param name="Id">Identifier of the order.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>.</param>
/// <param name="SupplierId">New supplier.</param>
/// <param name="BranchId">New destination branch.</param>
/// <param name="ExpectedAt">New expected date.</param>
/// <param name="Note">New note (empty clears it).</param>
public sealed record UpdatePurchaseOrderCommand(Guid Id, int ExpectedVersion, Guid? SupplierId, Guid? BranchId, DateOnly? ExpectedAt, string? Note) : ICommand<PurchaseOrderDto>;

/// <summary>PUT /purchase-orders/{id}/lines: replaces the lines of a DRAFT order.</summary>
/// <param name="Id">Identifier of the order.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>.</param>
/// <param name="Lines">The new lines.</param>
public sealed record ReplacePurchaseLinesCommand(Guid Id, int ExpectedVersion, IReadOnlyList<PurchaseLineInput>? Lines) : ICommand<PurchaseOrderDto>;

/// <summary>POST /purchase-orders/{id}/approve.</summary>
/// <param name="Id">Identifier of the order.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
[Audited(PermissionCodes.PurchasingOrdersApprove)]
public sealed record ApprovePurchaseOrderCommand(Guid Id, int? ExpectedVersion) : ICommand<PurchaseOrderDto>;

/// <summary>POST /purchase-orders/{id}/cancel.</summary>
/// <param name="Id">Identifier of the order.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
[Audited(PermissionCodes.PurchasingOrdersManage)]
public sealed record CancelPurchaseOrderCommand(Guid Id, int? ExpectedVersion) : ICommand<PurchaseOrderDto>;

/// <summary>POST /purchase-orders/{id}/close: closes by hand what is still pending.</summary>
/// <param name="Id">Identifier of the order.</param>
/// <param name="ExpectedVersion">Version from <c>If-Match</c>, when the client sent one.</param>
[Audited(PermissionCodes.PurchasingOrdersManage)]
public sealed record ClosePurchaseOrderCommand(Guid Id, int? ExpectedVersion) : ICommand<PurchaseOrderDto>;

/// <summary>GET /purchase-orders/{id}.</summary>
/// <param name="Id">Identifier of the order.</param>
public sealed record GetPurchaseOrderQuery(Guid Id) : IQuery<PurchaseOrderDto>;

/// <summary>GET /purchase-orders.</summary>
/// <param name="SupplierId">Optional supplier filter.</param>
/// <param name="BranchId">Optional branch filter.</param>
/// <param name="Status">Optional status filter.</param>
/// <param name="Limit">Requested page size.</param>
/// <param name="Cursor">Opaque cursor of the previous page.</param>
/// <param name="Sort">The <c>sort</c> query value, or null for the default order.</param>
public sealed record ListPurchaseOrdersQuery(Guid? SupplierId, Guid? BranchId, string? Status, int? Limit, string? Cursor, string? Sort) : IQuery<CursorPage<PurchaseOrderDto>>;
