// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Which variants a physical count covers (INV-04 RN-3).</summary>
public enum CountScope
{
    /// <summary>Every variant that has a stock level in the branch.</summary>
    Full,

    /// <summary>Only the variants named when the count was created, plus those added while counting.</summary>
    Partial,
}
