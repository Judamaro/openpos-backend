// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Lifecycle of a stock adjustment (INV-01).</summary>
public enum AdjustmentStatus
{
    /// <summary>Created but not applied to the stock yet.</summary>
    Draft,

    /// <summary>Applied to the stock; it can only be undone by a reversal.</summary>
    Posted,

    /// <summary>Undone by a posted reversal adjustment.</summary>
    Reversed,
}
