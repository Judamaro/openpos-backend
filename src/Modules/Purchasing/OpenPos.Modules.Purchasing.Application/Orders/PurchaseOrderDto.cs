// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Orders;

/// <summary>One line of a purchase order as returned by the API.</summary>
/// <param name="Id">Identifier of the line.</param>
/// <param name="LineNo">1-based position of the line.</param>
/// <param name="VariantId">Variant ordered.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="DisplayName">Display name of the variant.</param>
/// <param name="QuantityOrdered">Quantity ordered.</param>
/// <param name="UnitCost">Net unit cost.</param>
/// <param name="QuantityReceived">Quantity received so far.</param>
/// <param name="QuantityPending">Quantity still to receive.</param>
public sealed record PurchaseOrderLineDto(
    Guid Id,
    int LineNo,
    Guid VariantId,
    string Sku,
    string DisplayName,
    [property: QuantityString] decimal QuantityOrdered,
    [property: MoneyString] decimal UnitCost,
    [property: QuantityString] decimal QuantityReceived,
    [property: QuantityString] decimal QuantityPending);

/// <summary>A purchase order with its lines as returned by the API.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Number">Sequential number.</param>
/// <param name="Code">Display code (<c>PO-000042</c>).</param>
/// <param name="SupplierId">The supplier.</param>
/// <param name="BranchId">The destination branch.</param>
/// <param name="Status">DRAFT, APPROVED, PARTIALLY_RECEIVED, RECEIVED, CANCELLED or CLOSED.</param>
/// <param name="ExpectedAt">Expected delivery date.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="Currency">Base currency the order is expressed in.</param>
/// <param name="Subtotal">Σ quantity × unit cost, rounded to the currency.</param>
/// <param name="ApprovedBy">User that approved it.</param>
/// <param name="ApprovedAt">Instant it was approved.</param>
/// <param name="ClosedBy">User that closed it.</param>
/// <param name="ClosedAt">Instant it was closed.</param>
/// <param name="CancelledAt">Instant it was cancelled.</param>
/// <param name="CreatedBy">User that created it.</param>
/// <param name="CreatedAt">Instant it was created.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
/// <param name="Lines">Lines of the order.</param>
public sealed record PurchaseOrderDto(
    Guid Id,
    long Number,
    string Code,
    Guid SupplierId,
    Guid BranchId,
    string Status,
    DateOnly? ExpectedAt,
    string? Note,
    string Currency,
    [property: MoneyString] decimal Subtotal,
    Guid? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    Guid? ClosedBy,
    DateTimeOffset? ClosedAt,
    DateTimeOffset? CancelledAt,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    int Version,
    IReadOnlyList<PurchaseOrderLineDto> Lines) : IVersioned;
