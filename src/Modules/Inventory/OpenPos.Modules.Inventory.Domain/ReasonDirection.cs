// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Which stock directions an adjustment reason accepts (INV-01 RN-2).</summary>
public enum ReasonDirection
{
    /// <summary>Only positive deltas (stock entries).</summary>
    In,

    /// <summary>Only negative deltas (stock exits).</summary>
    Out,

    /// <summary>Deltas of either sign.</summary>
    Both,
}
