// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>The kind of a line of the loyalty ledger of a customer (CLI-03 RN-2). Every line carries signed points; the balance is their sum.</summary>
public enum LoyaltyEntryType
{
    /// <summary>Points earned by a completed sale (positive).</summary>
    Earn,

    /// <summary>Points redeemed as a discount of a sale (negative).</summary>
    Redeem,

    /// <summary>The reversal of the points earned by a voided sale (negative).</summary>
    Reversal,

    /// <summary>The points of a voided sale given back to the customer (positive).</summary>
    Refund,

    /// <summary>A manual correction, positive or negative, always with a reason.</summary>
    Adjustment,
}
