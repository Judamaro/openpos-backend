// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Lifecycle of a physical count (INV-04 RN-1).</summary>
public enum CountStatus
{
    /// <summary>Being counted; quantities can be recorded.</summary>
    Open,

    /// <summary>Counting finished and waiting for review and posting.</summary>
    Submitted,

    /// <summary>Differences applied to the stock; final.</summary>
    Posted,

    /// <summary>Abandoned without touching the stock; final.</summary>
    Cancelled,
}
