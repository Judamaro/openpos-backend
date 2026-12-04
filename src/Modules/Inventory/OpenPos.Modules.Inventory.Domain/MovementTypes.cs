// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Which sign each movement type may carry.</summary>
public static class MovementTypes
{
    /// <summary>Types that can only add stock.</summary>
    /// <param name="type">The movement type.</param>
    /// <returns>True when the type is an entry.</returns>
    public static bool IsEntry(MovementType type) =>
        type is MovementType.Initial or MovementType.SaleVoid or MovementType.Return or MovementType.AdjustmentIn
            or MovementType.TransferIn or MovementType.PurchaseReceipt;

    /// <summary>Types that can only remove stock.</summary>
    /// <param name="type">The movement type.</param>
    /// <returns>True when the type is an exit.</returns>
    public static bool IsExit(MovementType type) =>
        type is MovementType.Sale or MovementType.AdjustmentOut or MovementType.TransferOut or MovementType.ModifierConsumption;

    /// <summary>True when <paramref name="quantity"/> has the sign the type requires (COUNT_ADJUST may be either).</summary>
    /// <param name="type">The movement type.</param>
    /// <param name="quantity">The signed quantity.</param>
    /// <returns>True when the quantity is non-zero and its sign suits the type.</returns>
    public static bool AllowsSign(MovementType type, decimal quantity) =>
        quantity != 0 && (IsEntry(type) ? quantity > 0 : !IsExit(type) || quantity < 0);

    /// <summary>
    /// Types that record what was physically found, so an exit must never be rejected for lack of stock (INV-04 RN-9): the count reflects
    /// reality even where the system believed there was more or less, and whatever the variant's <c>allow_negative_stock</c> says.
    /// </summary>
    /// <param name="type">The movement type.</param>
    /// <returns>True when the type may take on_hand below zero.</returns>
    public static bool IgnoresNegativeStockRule(MovementType type) => type == MovementType.CountAdjust;
}
