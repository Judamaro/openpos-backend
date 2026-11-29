// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Kind of a stock movement (INV-01 RN-1). Stored and serialized as UPPER_SNAKE (<c>SALE_VOID</c>).</summary>
public enum MovementType
{
    /// <summary>Opening balance loaded by the initial-stock import.</summary>
    Initial,

    /// <summary>Stock that left because of a sale.</summary>
    Sale,

    /// <summary>Stock returned because a sale was voided.</summary>
    SaleVoid,

    /// <summary>Stock returned by a customer.</summary>
    Return,

    /// <summary>Entry recorded by a stock adjustment.</summary>
    AdjustmentIn,

    /// <summary>Exit recorded by a stock adjustment.</summary>
    AdjustmentOut,

    /// <summary>Correction after a physical count; may carry either sign.</summary>
    CountAdjust,

    /// <summary>Stock leaving a branch in a transfer.</summary>
    TransferOut,

    /// <summary>Stock arriving at a branch in a transfer.</summary>
    TransferIn,

    /// <summary>Stock received from a supplier purchase.</summary>
    PurchaseReceipt,

    /// <summary>Stock consumed by the modifiers of a sold item.</summary>
    ModifierConsumption,
}
