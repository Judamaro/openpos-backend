// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>How a code was resolved by <see cref="ICatalogReader.FindByCodeAsync"/>.</summary>
public enum CodeMatch
{
    /// <summary>The code is a barcode of the variant.</summary>
    Barcode,

    /// <summary>The code is the SKU of the variant.</summary>
    Sku,

    /// <summary>The code is a scale barcode.</summary>
    Scale,
}
