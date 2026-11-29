// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Whether a tax rate or profile can be used.</summary>
public enum TaxStatus
{
    /// <summary>The rate or profile can be used.</summary>
    Active,

    /// <summary>The rate or profile is kept for history but not applied.</summary>
    Inactive,
}
