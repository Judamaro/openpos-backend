// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Imports;

/// <summary>Limits of the synchronous initial-stock import.</summary>
public static class InitialStockLimits
{
    /// <summary>Maximum number of data rows.</summary>
    public const int MaxRows = 10_000;

    /// <summary>Maximum size of the file in bytes.</summary>
    public const int MaxBytes = 5 * 1024 * 1024;
}
