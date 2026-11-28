// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Whether a movement moved <c>on_hand</c> across the low-stock threshold (INV-03 RN-2).</summary>
public enum ThresholdCrossing
{
    /// <summary>The movement did not cross the threshold.</summary>
    None,

    /// <summary>on_hand went from above the threshold to at or below it.</summary>
    BecameLow,

    /// <summary>on_hand went from at or below the threshold back above it.</summary>
    Replenished,
}
