// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Pricing;

/// <summary>Role limits on discounts (POS-03 RN-4): the effective percentage combines the line and the document discount.</summary>
public static class DiscountLimits
{
    /// <summary><c>(1 - net_final / gross) x 100</c> where <c>net_final = gross - line discount - document share</c>; 0 for a zero gross.</summary>
    public static decimal EffectivePercent(decimal gross, decimal amountAfterDiscounts) =>
        gross <= 0 ? 0m : (gross - amountAfterDiscounts) / gross * 100m;

    /// <summary>
    /// Whether the combined discount of a line is above <paramref name="limitPercent"/>. A percentage discount at the limit rounds to a few
    /// minor units; the allowance is the discount that exactly the limit produces on the gross (rounded like the engine does) plus one
    /// minor unit when a document share (itself rounded) takes part, so a cashier with a 5 % limit can always apply 5 %.
    /// </summary>
    public static bool Exceeds(decimal gross, decimal amountAfterDiscounts, decimal limitPercent, int minorUnits, RoundingMode mode, bool hasDocumentShare)
    {
        var discount = gross - amountAfterDiscounts;
        var allowed = Rounding.Round(gross * limitPercent / 100m, minorUnits, mode);
        if (hasDocumentShare)
        {
            allowed += new decimal(1, 0, 0, false, (byte)minorUnits);
        }

        return discount > allowed;
    }
}
