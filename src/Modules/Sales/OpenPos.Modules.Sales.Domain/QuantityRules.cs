// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>POS-01 RN-3: quantities are positive, whole for UNIT, up to 3 decimals for WEIGHT and at most 99,999 per line.</summary>
public static class QuantityRules
{
    /// <summary>The max quantity.</summary>
    public const decimal MaxQuantity = 99_999m;

    /// <summary>The max lines.</summary>
    public const int MaxLines = 500;

    /// <summary>Validate.</summary>
    /// <param name="quantity">The quantity.</param>
    /// <param name="sellBy">The sell by.</param>
    /// <returns>The result.</returns>
    public static Result Validate(decimal quantity, SellBy sellBy)
    {
        if (quantity <= 0)
        {
            return SaleErrors.InvalidQuantity("The quantity must be greater than zero");
        }

        if (quantity > MaxQuantity)
        {
            return SaleErrors.InvalidQuantity($"The quantity must not exceed {MaxQuantity:0}");
        }

        if (sellBy == SellBy.Unit && quantity != decimal.Truncate(quantity))
        {
            return SaleErrors.InvalidQuantity("Products sold by unit need a whole quantity");
        }

        if (decimal.Round(quantity, 3) != quantity)
        {
            return SaleErrors.InvalidQuantity("At most 3 decimals are allowed");
        }

        return Result.Success();
    }
}
