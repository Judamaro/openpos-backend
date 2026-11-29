// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Persistence;

/// <summary>Per-branch counter behind the adjustment numbers.</summary>
internal sealed class AdjustmentCounterRow
{
    /// <summary>Gets or sets the branch the counter belongs to.</summary>
    public Guid BranchId { get; set; }

    /// <summary>Gets or sets the last number handed out.</summary>
    public long LastNumber { get; set; }
}
