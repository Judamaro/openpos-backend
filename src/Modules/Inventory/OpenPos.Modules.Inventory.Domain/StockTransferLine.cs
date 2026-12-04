// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>One variant of a stock transfer: what was sent, at which cost, and what arrived.</summary>
public sealed class StockTransferLine : VersionedEntity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private StockTransferLine()
    {
    }

    /// <summary>Gets the transfer the line belongs to.</summary>
    public Guid TransferId { get; private set; }

    /// <summary>Gets the 1-based position of the line in the transfer.</summary>
    public int LineNo { get; private set; }

    /// <summary>Gets the variant that travels.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the quantity sent.</summary>
    public decimal QuantitySent { get; private set; }

    /// <summary>Gets the cost at which the stock left the origin; null until dispatched.</summary>
    public decimal? UnitCost { get; private set; }

    /// <summary>Gets the quantity that arrived; null until received.</summary>
    public decimal? QuantityReceived { get; private set; }

    /// <summary>Gets the quantity that did not arrive; null until received.</summary>
    public decimal? QuantityShort { get; private set; }

    internal static StockTransferLine Create(Guid transferId, int lineNo, Guid variantId, decimal quantity) =>
        new() { Id = Guid.CreateVersion7(), TransferId = transferId, LineNo = lineNo, VariantId = variantId, QuantitySent = quantity };

    internal void RecordDispatch(decimal unitCost) => UnitCost = unitCost;

    internal void RecordReceipt(decimal received)
    {
        QuantityReceived = received;
        QuantityShort = QuantitySent - received;
    }
}
