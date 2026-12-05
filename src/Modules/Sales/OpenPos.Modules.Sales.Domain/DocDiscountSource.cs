// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>Where the document discount of a sale comes from (CLI-03 RN-7): there is only one per sale.</summary>
public enum DocDiscountSource
{
    /// <summary>A cashier or supervisor typed it (POS-03); subject to the discount limit of the role and a reason.</summary>
    Manual,

    /// <summary>Loyalty points redeemed by the customer (CLI-03 RN-3); no role limit and no reason.</summary>
    Loyalty,

    /// <summary>A coupon applied by code (CLI-03 RN-6); no role limit and no reason.</summary>
    Coupon,
}
