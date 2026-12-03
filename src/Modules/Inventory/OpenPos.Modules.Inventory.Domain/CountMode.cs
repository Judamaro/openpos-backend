// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>How a recorded quantity combines with the one already counted (INV-04 RN-4).</summary>
public enum CountMode
{
    /// <summary>The quantity replaces the counted one.</summary>
    Set,

    /// <summary>The quantity is added to the counted one (unit-by-unit scanning).</summary>
    Add,
}
