// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>INV-04 RN-4: a counted quantity is zero or more, whole for items sold by unit and with at most three decimals.</summary>
public static class CountQuantityRules
{
    /// <summary>The largest quantity that can be counted for one variant.</summary>
    public const decimal MaxQuantity = 1_000_000m;

    /// <summary>Checks a counted quantity against the rules of the product.</summary>
    /// <param name="quantity">The quantity to record.</param>
    /// <param name="wholeUnitsOnly">Whether the product is sold by unit, so only whole quantities are valid.</param>
    /// <returns>Success, or INVALID_QUANTITY.</returns>
    public static Result Validate(decimal quantity, bool wholeUnitsOnly)
    {
        if (quantity < 0)
        {
            return StockCountErrors.InvalidQuantity("the quantity must not be negative");
        }

        if (quantity > MaxQuantity)
        {
            return StockCountErrors.InvalidQuantity($"the quantity must not exceed {MaxQuantity:0}");
        }

        if (wholeUnitsOnly && quantity != decimal.Truncate(quantity))
        {
            return StockCountErrors.InvalidQuantity("items sold by unit need a whole quantity");
        }

        return decimal.Round(quantity, 3) == quantity ? Result.Success() : StockCountErrors.InvalidQuantity("at most 3 decimals are allowed");
    }
}
