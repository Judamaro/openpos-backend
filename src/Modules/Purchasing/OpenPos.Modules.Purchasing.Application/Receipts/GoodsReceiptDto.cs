// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Receipts;

/// <summary>One line of a goods receipt as returned by the API.</summary>
/// <param name="Id">Identifier of the line.</param>
/// <param name="LineNo">1-based position of the line.</param>
/// <param name="PoLineId">The purchase order line it receives, if any.</param>
/// <param name="VariantId">Variant received.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="DisplayName">Display name of the variant.</param>
/// <param name="Quantity">Quantity received.</param>
/// <param name="UnitCost">Net unit cost.</param>
public sealed record GoodsReceiptLineDto(
    Guid Id,
    int LineNo,
    Guid? PoLineId,
    Guid VariantId,
    string Sku,
    string DisplayName,
    [property: QuantityString] decimal Quantity,
    [property: MoneyString] decimal UnitCost);

/// <summary>A goods receipt with its lines as returned by the API.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Number">Sequential number.</param>
/// <param name="Code">Display code (<c>GR-000042</c>).</param>
/// <param name="SupplierId">The supplier.</param>
/// <param name="BranchId">The branch that receives the goods.</param>
/// <param name="PurchaseOrderId">The purchase order, or null for a direct receipt.</param>
/// <param name="Status">DRAFT, POSTED or CANCELLED.</param>
/// <param name="SupplierInvoiceNumber">Number of the supplier's invoice.</param>
/// <param name="ReceivedAt">Instant the goods arrived.</param>
/// <param name="Note">Free-text note.</param>
/// <param name="Total">Σ quantity × unit cost, rounded to the currency.</param>
/// <param name="PostedBy">User that posted it.</param>
/// <param name="PostedAt">Instant it was posted.</param>
/// <param name="AuthorizedBy">User that authorized an over-receipt.</param>
/// <param name="CancelledAt">Instant it was cancelled.</param>
/// <param name="CreatedBy">User that created it.</param>
/// <param name="CreatedAt">Instant it was created.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
/// <param name="Lines">Lines of the receipt.</param>
public sealed record GoodsReceiptDto(
    Guid Id,
    long Number,
    string Code,
    Guid SupplierId,
    Guid BranchId,
    Guid? PurchaseOrderId,
    string Status,
    string? SupplierInvoiceNumber,
    DateTimeOffset ReceivedAt,
    string? Note,
    [property: MoneyString] decimal Total,
    Guid? PostedBy,
    DateTimeOffset? PostedAt,
    Guid? AuthorizedBy,
    DateTimeOffset? CancelledAt,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    int Version,
    IReadOnlyList<GoodsReceiptLineDto> Lines) : IVersioned;
