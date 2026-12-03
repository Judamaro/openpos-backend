// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>One variant of a goods receipt: what arrived and at which cost.</summary>
public sealed class GoodsReceiptLine : VersionedEntity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private GoodsReceiptLine()
    {
    }

    /// <summary>Gets the receipt the line belongs to.</summary>
    public Guid GoodsReceiptId { get; private set; }

    /// <summary>Gets the 1-based position of the line.</summary>
    public int LineNo { get; private set; }

    /// <summary>Gets the purchase order line it receives, if the receipt has an order.</summary>
    public Guid? PoLineId { get; private set; }

    /// <summary>Gets the variant received.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the quantity received.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>Gets the net unit cost.</summary>
    public decimal UnitCost { get; private set; }

    internal static GoodsReceiptLine Create(Guid receiptId, int lineNo, Guid? poLineId, Guid variantId, decimal quantity, decimal unitCost) =>
        new() { Id = Guid.CreateVersion7(), GoodsReceiptId = receiptId, LineNo = lineNo, PoLineId = poLineId, VariantId = variantId, Quantity = quantity, UnitCost = unitCost };
}
