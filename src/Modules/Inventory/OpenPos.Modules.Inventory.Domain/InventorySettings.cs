// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Business-wide inventory settings (single row).</summary>
public sealed class InventorySettings : IVersioned
{
    /// <summary>The default approval threshold (500,000 in the business currency, INV-01 RN-7).</summary>
    public const decimal DefaultApprovalThreshold = 500_000m;

    /// <summary>Required by Entity Framework Core.</summary>
    private InventorySettings()
    {
    }

    /// <summary>Gets the key of the single settings row (always 1).</summary>
    public short Id { get; private set; } = 1;

    /// <summary>Gets the optimistic-concurrency version; 0 while the row has not been stored yet.</summary>
    public int Version { get; private set; }

    /// <summary>Gets the adjustment value above which posting needs approval.</summary>
    public decimal AdjustmentApprovalThreshold { get; private set; } = DefaultApprovalThreshold;

    /// <summary>Gets the instant of the last update.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Gets the user that made the last update, if known.</summary>
    public Guid? UpdatedBy { get; private set; }

    /// <summary>Creates the default settings.</summary>
    /// <returns>Settings with the default approval threshold.</returns>
    public static InventorySettings Defaults() => new();

    /// <summary>An adjustment worth more than the threshold needs <c>inventory.adjust.approve</c> or an override (strictly above).</summary>
    /// <param name="value">Value of the adjustment.</param>
    /// <param name="threshold">Approval threshold in force.</param>
    /// <returns>True when the value is strictly above the threshold.</returns>
    public static bool RequiresApproval(decimal value, decimal threshold) => value > threshold;

    /// <summary>Changes the approval threshold.</summary>
    /// <param name="threshold">New threshold: zero or more, at most four decimals.</param>
    /// <param name="by">User that makes the change.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or a validation error for an invalid value.</returns>
    public Result SetApprovalThreshold(decimal threshold, Guid? by, DateTimeOffset now)
    {
        if (threshold < 0 || decimal.Round(threshold, 4) != threshold)
        {
            return InventorySettingsErrors.InvalidApprovalThreshold();
        }

        AdjustmentApprovalThreshold = threshold;
        UpdatedAt = now;
        UpdatedBy = by;
        return Result.Success();
    }
}
