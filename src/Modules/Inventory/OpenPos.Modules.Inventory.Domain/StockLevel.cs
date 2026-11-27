// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Whether a movement moved <c>on_hand</c> across the low-stock threshold (INV-03 RN-2).</summary>
public enum ThresholdCrossing
{
    None,

    /// <summary>on_hand went from above the threshold to at or below it.</summary>
    BecameLow,

    /// <summary>on_hand went from at or below the threshold back above it.</summary>
    Replenished,
}

/// <summary>What the caller asks the ledger to apply. <paramref name="Threshold"/> is the effective threshold (null or 0: alerts disabled).</summary>
public sealed record MovementInput(MovementType Type, decimal Quantity, decimal? UnitCost, bool AllowNegative, decimal? Threshold);

/// <summary>What happened when a movement was applied.</summary>
public sealed record AppliedMovement(
    MovementType Type,
    decimal Quantity,
    decimal UnitCost,
    decimal PreviousOnHand,
    decimal BalanceAfter,
    decimal AvgCostAfter,
    ThresholdCrossing Crossing,
    decimal NegativeShortfall);

/// <summary>
/// The stock of one variant in one branch (INV-01..03): the projection of its movements and the <b>only</b> way to change
/// <c>on_hand</c>. All rules are here and pure: weighted average cost, the D-05 negative rule and threshold crossings. The caller
/// holds a row lock (<c>SELECT ... FOR UPDATE</c>) while it applies movements and persists the result in the same transaction.
/// </summary>
public sealed class StockLevel : IVersioned
{
    private StockLevel()
    {
    }

    public Guid BranchId { get; private set; }

    public Guid VariantId { get; private set; }

    public decimal OnHand { get; private set; }

    public decimal Reserved { get; private set; }

    public decimal AvgCost { get; private set; }

    /// <summary>Per-branch override of the variant's threshold. Null: use the variant's. 0: alerts disabled in this branch.</summary>
    public decimal? LowStockThreshold { get; private set; }

    /// <summary>Incremented by the persistence layer on every update.</summary>
    public int Version { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>What can still be sold: on_hand minus what is reserved.</summary>
    public decimal Available => OnHand - Reserved;

    public static StockLevel Empty(Guid branchId, Guid variantId, DateTimeOffset now) =>
        new() { BranchId = branchId, VariantId = variantId, UpdatedAt = now };

    /// <summary>The threshold in force: the branch override when set, else the variant's. Null or not positive means disabled.</summary>
    public static decimal? EffectiveThreshold(decimal? branchOverride, decimal? variantThreshold)
    {
        var value = branchOverride ?? variantThreshold;
        return value is > 0 ? value : null;
    }

    /// <summary>True when on_hand is at or below the effective threshold (the stock list filter and the reorder list).</summary>
    public bool IsLow(decimal? variantThreshold) => EffectiveThreshold(LowStockThreshold, variantThreshold) is { } t && OnHand <= t;

    /// <summary>Weighted average cost after an entry (INV-01 RN-4). With on_hand at or below zero the new average is the entry cost.</summary>
    public static decimal WeightedAverage(decimal onHand, decimal avgCost, decimal quantity, decimal unitCost) =>
        onHand <= 0
            ? Round4(unitCost)
            : Round4(((onHand * avgCost) + (quantity * unitCost)) / (onHand + quantity));

    public static decimal Round4(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Applies a movement. Fails with INVALID_QUANTITY (zero, more than 3 decimals, sign not allowed for the type), a validation
    /// error (entry without a valid cost) or INSUFFICIENT_STOCK (D-05: it would leave the available quantity below zero and negative
    /// stock is not allowed). A failed call changes nothing.
    /// </summary>
    public Result<AppliedMovement> Apply(MovementInput input, DateTimeOffset now)
    {
        var quantity = input.Quantity;
        if (quantity == 0 || decimal.Round(quantity, 3) != quantity)
        {
            return Error.From(ErrorCodes.InvalidQuantity, detail: "the quantity must be non-zero with at most 3 decimals");
        }

        if (!MovementTypes.AllowsSign(input.Type, quantity))
        {
            return Error.From(ErrorCodes.InvalidQuantity, detail: $"a {input.Type} movement cannot have the sign of {quantity}");
        }

        var previous = OnHand;
        var after = previous + quantity;
        decimal unitCost;
        var avgAfter = AvgCost;

        if (quantity > 0)
        {
            if (input.UnitCost is null or < 0)
            {
                return Error.Validation("unit_cost", "an entry needs a unit cost of zero or more");
            }

            unitCost = Round4(input.UnitCost.Value);
            avgAfter = WeightedAverage(previous, AvgCost, quantity, unitCost);
        }
        else
        {
            if (!input.AllowNegative && Available + quantity < 0)
            {
                return Error.From(ErrorCodes.InsufficientStock, detail: $"requested {-quantity}, available {Available}");
            }

            unitCost = AvgCost;
        }

        var crossing = ThresholdCrossing.None;
        if (input.Threshold is { } threshold && threshold > 0)
        {
            if (previous > threshold && after <= threshold)
            {
                crossing = ThresholdCrossing.BecameLow;
            }
            else if (previous <= threshold && after > threshold)
            {
                crossing = ThresholdCrossing.Replenished;
            }
        }

        OnHand = after;
        AvgCost = avgAfter;
        UpdatedAt = now;

        var shortfall = quantity < 0 && after < 0 ? Math.Min(-quantity, -after) : 0m;
        return new AppliedMovement(input.Type, quantity, unitCost, previous, after, avgAfter, crossing, shortfall);
    }

    /// <summary>Sets or clears the branch override (INV-03). A negative value is rejected.</summary>
    public Result SetThresholdOverride(decimal? threshold, DateTimeOffset now)
    {
        if (threshold is < 0 || (threshold is { } t && decimal.Round(t, 3) != t))
        {
            return Error.Validation("low_stock_threshold", "must be zero or more with at most 3 decimals");
        }

        LowStockThreshold = threshold;
        UpdatedAt = now;
        return Result.Success();
    }
}
