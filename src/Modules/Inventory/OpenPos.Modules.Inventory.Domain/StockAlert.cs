// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>
/// Low-stock alert of one variant in one branch (INV-03). At most one is ACTIVE per (branch, variant): a partial unique index backs
/// the rule that the row lock of the stock level already serializes.
/// </summary>
public sealed class StockAlert : VersionedEntity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private StockAlert()
    {
    }

    /// <summary>Gets the branch where the stock is low.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the variant whose stock is low.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the threshold in force when the alert was raised.</summary>
    public decimal Threshold { get; private set; }

    /// <summary>Gets the on_hand quantity when the alert was raised.</summary>
    public decimal OnHandAtTrigger { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public AlertStatus Status { get; private set; }

    /// <summary>Gets the instant the alert was raised.</summary>
    public DateTimeOffset TriggeredAt { get; private set; }

    /// <summary>Gets the instant the alert was cleared, if it was.</summary>
    public DateTimeOffset? ClearedAt { get; private set; }

    /// <summary>Gets the user that dismissed the alert, if any.</summary>
    public Guid? DismissedBy { get; private set; }

    /// <summary>Gets the instant the alert was dismissed, if it was.</summary>
    public DateTimeOffset? DismissedAt { get; private set; }

    /// <summary>Raises an ACTIVE alert.</summary>
    /// <param name="branchId">Branch where the stock is low.</param>
    /// <param name="variantId">Variant whose stock is low.</param>
    /// <param name="threshold">Threshold in force.</param>
    /// <param name="onHand">on_hand quantity that triggered the alert.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>The new alert.</returns>
    public static StockAlert Trigger(Guid branchId, Guid variantId, decimal threshold, decimal onHand, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BranchId = branchId,
            VariantId = variantId,
            Threshold = threshold,
            OnHandAtTrigger = onHand,
            Status = AlertStatus.Active,
            TriggeredAt = now,
        };

    /// <summary>Re-arms the alert: the stock is back above the threshold.</summary>
    /// <param name="now">Current instant.</param>
    public void Clear(DateTimeOffset now)
    {
        if (Status == AlertStatus.Active)
        {
            Status = AlertStatus.Cleared;
            ClearedAt = now;
        }
    }

    /// <summary>The user acknowledged the alert while the stock is still low. INVALID_STATE unless ACTIVE.</summary>
    /// <param name="by">User that dismisses the alert.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or INVALID_STATE when the alert is not ACTIVE.</returns>
    public Result Dismiss(Guid? by, DateTimeOffset now)
    {
        if (Status != AlertStatus.Active)
        {
            return StockAlertErrors.NotActive(Status);
        }

        Status = AlertStatus.Dismissed;
        DismissedBy = by;
        DismissedAt = now;
        return Result.Success();
    }
}
