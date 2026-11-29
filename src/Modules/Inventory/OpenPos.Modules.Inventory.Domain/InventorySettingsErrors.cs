// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Catalog of the expected errors of the inventory settings (the codes are those of Annex C of the spec).</summary>
public static class InventorySettingsErrors
{
    /// <summary>The approval threshold is negative or has more than four decimals.</summary>
    /// <returns>VALIDATION_FAILED on <c>adjustment_approval_threshold</c>.</returns>
    public static Error InvalidApprovalThreshold() =>
        Error.Validation("adjustment_approval_threshold", "must be zero or more with at most 4 decimals");
}
