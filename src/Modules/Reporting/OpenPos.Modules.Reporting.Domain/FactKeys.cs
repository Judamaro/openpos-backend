// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>Constants of the facts tables.</summary>
public static class FactKeys
{
    /// <summary>The <c>category_id</c> stored for variants without a category (the column is not nullable).</summary>
    public static readonly Guid NoCategory = Guid.Empty;
}
