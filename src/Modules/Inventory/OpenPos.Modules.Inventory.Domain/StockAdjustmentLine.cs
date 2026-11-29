// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>One variant and its signed change in an adjustment. The unit cost is the cost of an entry; it is filled with the actual cost when posted.</summary>
public sealed class StockAdjustmentLine
{
    /// <summary>Required by Entity Framework Core.</summary>
    private StockAdjustmentLine()
    {
    }

    /// <summary>Gets the identifier of the line.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the adjustment the line belongs to.</summary>
    public Guid AdjustmentId { get; private set; }

    /// <summary>Gets the 1-based position of the line in the adjustment.</summary>
    public int LineNo { get; private set; }

    /// <summary>Gets the variant whose stock changes.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the signed quantity change.</summary>
    public decimal QuantityDelta { get; private set; }

    /// <summary>Gets the unit cost of the movement, if known.</summary>
    public decimal? UnitCost { get; private set; }

    internal static StockAdjustmentLine Create(Guid adjustmentId, int lineNo, Guid variantId, decimal delta, decimal? unitCost) =>
        new() { Id = Guid.CreateVersion7(), AdjustmentId = adjustmentId, LineNo = lineNo, VariantId = variantId, QuantityDelta = delta, UnitCost = unitCost };

    internal void RecordCost(decimal unitCost) => UnitCost = unitCost;
}
