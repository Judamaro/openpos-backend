// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Lifecycle of a low-stock alert (INV-03).</summary>
public enum AlertStatus
{
    /// <summary>The stock is at or below the threshold and nobody dealt with it yet.</summary>
    Active,

    /// <summary>The stock rose back above the threshold and the alert was re-armed.</summary>
    Cleared,

    /// <summary>A user acknowledged the alert while the stock was still low.</summary>
    Dismissed,
}
