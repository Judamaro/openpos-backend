// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Kind of a stock movement (INV-01 RN-1). Stored and serialized as UPPER_SNAKE (<c>SALE_VOID</c>).</summary>
public enum MovementType
{
    Initial,
    Sale,
    SaleVoid,
    Return,
    AdjustmentIn,
    AdjustmentOut,
    CountAdjust,
    TransferOut,
    TransferIn,
    PurchaseReceipt,
    ModifierConsumption,
}

/// <summary>Which sign each movement type may carry.</summary>
public static class MovementTypes
{
    /// <summary>Types that can only add stock.</summary>
    public static bool IsEntry(MovementType type) =>
        type is MovementType.Initial or MovementType.SaleVoid or MovementType.Return or MovementType.AdjustmentIn
            or MovementType.TransferIn or MovementType.PurchaseReceipt;

    /// <summary>Types that can only remove stock.</summary>
    public static bool IsExit(MovementType type) =>
        type is MovementType.Sale or MovementType.AdjustmentOut or MovementType.TransferOut or MovementType.ModifierConsumption;

    /// <summary>True when <paramref name="quantity"/> has the sign the type requires (COUNT_ADJUST may be either).</summary>
    public static bool AllowsSign(MovementType type, decimal quantity) =>
        quantity != 0 && (IsEntry(type) ? quantity > 0 : !IsExit(type) || quantity < 0);
}
