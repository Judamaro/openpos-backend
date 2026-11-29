// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>What an import does with the rows of the file.</summary>
public enum ImportMode
{
    /// <summary>Only creates products; rows of existing SKUs are errors.</summary>
    CreateOnly,

    /// <summary>Only updates existing products; rows of unknown SKUs are errors.</summary>
    UpdateOnly,

    /// <summary>Creates the missing products and updates the existing ones.</summary>
    Upsert,
}
