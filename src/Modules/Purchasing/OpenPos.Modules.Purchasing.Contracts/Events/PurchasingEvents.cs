// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Contracts.Events;

/// <summary>A supplier was created.</summary>
/// <param name="SupplierId">The supplier.</param>
/// <param name="Name">Its name.</param>
/// <param name="Code">Its code, if any.</param>
[IntegrationEventType("supplier.created")]
public sealed record SupplierCreated(Guid SupplierId, string Name, string? Code) : IIntegrationEvent;

/// <summary>A supplier was changed; <paramref name="ChangedFields"/> lists the wire names of the fields that changed.</summary>
/// <param name="SupplierId">The supplier.</param>
/// <param name="ChangedFields">The fields that changed (<c>status</c> among them for a deactivation).</param>
[IntegrationEventType("supplier.updated")]
public sealed record SupplierUpdated(Guid SupplierId, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

/// <summary>A purchase order was approved.</summary>
/// <param name="OrderId">The order.</param>
/// <param name="Number">Its sequential number.</param>
/// <param name="SupplierId">The supplier.</param>
/// <param name="BranchId">The destination branch.</param>
/// <param name="Subtotal">The subtotal of the order.</param>
/// <param name="LineCount">Number of lines.</param>
[IntegrationEventType("purchase_order.approved")]
public sealed record PurchaseOrderApproved(Guid OrderId, long Number, Guid SupplierId, Guid BranchId, [property: MoneyString] decimal Subtotal, int LineCount) : IIntegrationEvent;

/// <summary>A purchase order was closed by hand, possibly with goods still pending.</summary>
/// <param name="OrderId">The order.</param>
/// <param name="Number">Its sequential number.</param>
/// <param name="SupplierId">The supplier.</param>
/// <param name="BranchId">The destination branch.</param>
/// <param name="PendingLines">Number of lines that still had goods pending.</param>
[IntegrationEventType("purchase_order.closed")]
public sealed record PurchaseOrderClosed(Guid OrderId, long Number, Guid SupplierId, Guid BranchId, int PendingLines) : IIntegrationEvent;

/// <summary>A line of a posted goods receipt.</summary>
/// <param name="VariantId">Variant received.</param>
/// <param name="Quantity">Quantity received.</param>
/// <param name="UnitCost">Net unit cost.</param>
public sealed record PurchaseReceiptLine(Guid VariantId, [property: QuantityString] decimal Quantity, [property: MoneyString] decimal UnitCost);

/// <summary>A goods receipt was posted: the goods entered the stock of the branch.</summary>
/// <param name="ReceiptId">The receipt.</param>
/// <param name="Number">Its sequential number.</param>
/// <param name="SupplierId">The supplier.</param>
/// <param name="BranchId">The branch that received the goods.</param>
/// <param name="PurchaseOrderId">The purchase order, or null for a direct receipt.</param>
/// <param name="Total">The total of the receipt.</param>
/// <param name="Lines">The lines that brought goods.</param>
[IntegrationEventType("purchase_receipt.posted")]
public sealed record PurchaseReceiptPosted(
    Guid ReceiptId,
    long Number,
    Guid SupplierId,
    Guid BranchId,
    Guid? PurchaseOrderId,
    [property: MoneyString] decimal Total,
    IReadOnlyList<PurchaseReceiptLine> Lines) : IIntegrationEvent;
