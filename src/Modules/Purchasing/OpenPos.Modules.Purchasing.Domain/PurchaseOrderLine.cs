// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>One variant of a purchase order: what was ordered, at which cost, and how much has been received.</summary>
public sealed class PurchaseOrderLine : VersionedEntity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private PurchaseOrderLine()
    {
    }

    /// <summary>Gets the order the line belongs to.</summary>
    public Guid PurchaseOrderId { get; private set; }

    /// <summary>Gets the 1-based position of the line.</summary>
    public int LineNo { get; private set; }

    /// <summary>Gets the variant ordered.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the quantity ordered.</summary>
    public decimal QuantityOrdered { get; private set; }

    /// <summary>Gets the net unit cost.</summary>
    public decimal UnitCost { get; private set; }

    /// <summary>Gets the quantity received by posted goods receipts.</summary>
    public decimal QuantityReceived { get; private set; }

    /// <summary>Gets the quantity still to receive (never negative).</summary>
    public decimal Pending => Math.Max(0m, QuantityOrdered - QuantityReceived);

    internal static PurchaseOrderLine Create(Guid orderId, int lineNo, PurchaseLineDraft draft) =>
        new() { Id = Guid.CreateVersion7(), PurchaseOrderId = orderId, LineNo = lineNo, VariantId = draft.VariantId, QuantityOrdered = draft.QuantityOrdered, UnitCost = draft.UnitCost };

    internal void Receive(decimal quantity) => QuantityReceived += quantity;
}
