// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Lifecycle of categories, products and variants.</summary>
public enum ItemStatus
{
    /// <summary>Visible in the POS and sellable.</summary>
    Active,

    /// <summary>Hidden from the POS but kept for reports.</summary>
    Archived,
}
