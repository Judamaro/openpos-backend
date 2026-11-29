// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>What the value digits of a scale barcode carry.</summary>
public enum ScaleValueKind
{
    /// <summary>The digits carry a price.</summary>
    Price,

    /// <summary>The digits carry a weight.</summary>
    Weight,
}
