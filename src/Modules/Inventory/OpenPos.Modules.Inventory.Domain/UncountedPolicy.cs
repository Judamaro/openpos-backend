// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>What happens to the variants of the scope that nobody counted when the count is submitted (INV-04 RN-6).</summary>
public enum UncountedPolicy
{
    /// <summary>They are not adjusted.</summary>
    Ignore,

    /// <summary>They are counted as zero.</summary>
    Zero,
}
