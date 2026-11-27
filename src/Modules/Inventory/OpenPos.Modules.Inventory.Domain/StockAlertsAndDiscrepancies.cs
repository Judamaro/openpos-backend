// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Inventory.Domain;

public enum AlertStatus
{
    Active,
    Cleared,
    Dismissed,
}

/// <summary>
/// Low-stock alert of one variant in one branch (INV-03). At most one is ACTIVE per (branch, variant): a partial unique index backs
/// the rule that the row lock of the stock level already serializes.
/// </summary>
public sealed class StockAlert : Entity<Guid>
{
    private StockAlert()
    {
    }

    public Guid BranchId { get; private set; }

    public Guid VariantId { get; private set; }

    public decimal Threshold { get; private set; }

    public decimal OnHandAtTrigger { get; private set; }

    public AlertStatus Status { get; private set; }

    public DateTimeOffset TriggeredAt { get; private set; }

    public DateTimeOffset? ClearedAt { get; private set; }

    public Guid? DismissedBy { get; private set; }

    public DateTimeOffset? DismissedAt { get; private set; }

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
    public void Clear(DateTimeOffset now)
    {
        if (Status == AlertStatus.Active)
        {
            Status = AlertStatus.Cleared;
            ClearedAt = now;
        }
    }

    /// <summary>The user acknowledged the alert while the stock is still low. INVALID_STATE unless ACTIVE.</summary>
    public Result Dismiss(Guid? by, DateTimeOffset now)
    {
        if (Status != AlertStatus.Active)
        {
            return Error.From(ErrorCodes.InvalidState, detail: $"the alert is {Status.ToString().ToUpperInvariant()}, not ACTIVE");
        }

        Status = AlertStatus.Dismissed;
        DismissedBy = by;
        DismissedAt = now;
        return Result.Success();
    }
}

public enum DiscrepancyStatus
{
    Open,
    Resolved,
}

/// <summary>An offline sale that left a negative balance the variant does not allow, waiting for a person to reconcile it (INV-02 RN-4).</summary>
public sealed class StockDiscrepancy : AggregateRoot<Guid>
{
    private StockDiscrepancy()
    {
    }

    public Guid BranchId { get; private set; }

    public Guid VariantId { get; private set; }

    public Guid? SaleId { get; private set; }

    public decimal QuantityShort { get; private set; }

    public DiscrepancyStatus Status { get; private set; }

    public Guid? ResolvedBy { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public string? ResolutionNote { get; private set; }

    public static StockDiscrepancy Open(Guid branchId, Guid variantId, Guid? saleId, decimal quantityShort) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BranchId = branchId,
            VariantId = variantId,
            SaleId = saleId,
            QuantityShort = quantityShort,
            Status = DiscrepancyStatus.Open,
        };

    public Result Resolve(Guid? by, string? note, DateTimeOffset now)
    {
        if (Status != DiscrepancyStatus.Open)
        {
            return Error.From(ErrorCodes.InvalidState, detail: "the discrepancy is already resolved");
        }

        Status = DiscrepancyStatus.Resolved;
        ResolvedBy = by;
        ResolvedAt = now;
        ResolutionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        return Result.Success();
    }
}

/// <summary>Business-wide inventory settings (single row).</summary>
public sealed class InventorySettings
{
    /// <summary>The default approval threshold (500,000 in the business currency, INV-01 RN-7).</summary>
    public const decimal DefaultApprovalThreshold = 500_000m;

    private InventorySettings()
    {
    }

    public short Id { get; private set; } = 1;

    public decimal AdjustmentApprovalThreshold { get; private set; } = DefaultApprovalThreshold;

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public static InventorySettings Defaults() => new();

    /// <summary>An adjustment worth more than the threshold needs <c>inventory.adjust.approve</c> or an override (strictly above).</summary>
    public static bool RequiresApproval(decimal value, decimal threshold) => value > threshold;

    public Result SetApprovalThreshold(decimal threshold, Guid? by, DateTimeOffset now)
    {
        if (threshold < 0 || decimal.Round(threshold, 4) != threshold)
        {
            return Error.Validation("adjustment_approval_threshold", "must be zero or more with at most 4 decimals");
        }

        AdjustmentApprovalThreshold = threshold;
        UpdatedAt = now;
        UpdatedBy = by;
        return Result.Success();
    }
}
