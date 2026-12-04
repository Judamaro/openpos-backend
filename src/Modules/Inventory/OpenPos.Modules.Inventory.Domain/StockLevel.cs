// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>
/// The stock of one variant in one branch (INV-01..03): the projection of its movements and the <b>only</b> way to change
/// <c>on_hand</c>. All rules are here and pure: weighted average cost, the D-05 negative rule and threshold crossings. The caller
/// holds a row lock (<c>SELECT ... FOR UPDATE</c>) while it applies movements and persists the result in the same transaction.
/// </summary>
public sealed class StockLevel : AuditedRow
{
    /// <summary>Required by Entity Framework Core.</summary>
    private StockLevel()
    {
    }

    /// <summary>Gets the branch that holds the stock.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the variant the stock belongs to.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the quantity physically in the branch.</summary>
    public decimal OnHand { get; private set; }

    /// <summary>Gets the quantity reserved and therefore not sellable.</summary>
    public decimal Reserved { get; private set; }

    /// <summary>Gets the weighted average unit cost of the stock on hand.</summary>
    public decimal AvgCost { get; private set; }

    /// <summary>Gets the per-branch override of the variant's threshold. Null: use the variant's. 0: alerts disabled in this branch.</summary>
    public decimal? LowStockThreshold { get; private set; }

    /// <summary>Gets what can still be sold: on_hand minus what is reserved.</summary>
    public decimal Available => OnHand - Reserved;

    /// <summary>Creates an empty stock level.</summary>
    /// <param name="branchId">Branch that holds the stock.</param>
    /// <param name="variantId">Variant the stock belongs to.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>A level with zero on hand and zero cost.</returns>
    public static StockLevel Empty(Guid branchId, Guid variantId, DateTimeOffset now) =>
        new() { BranchId = branchId, VariantId = variantId, UpdatedAt = now };

    /// <summary>The threshold in force: the branch override when set, else the variant's. Null or not positive means disabled.</summary>
    /// <param name="branchOverride">The branch-level override, if any.</param>
    /// <param name="variantThreshold">The threshold of the variant, if any.</param>
    /// <returns>The positive threshold in force, or null when alerts are disabled.</returns>
    public static decimal? EffectiveThreshold(decimal? branchOverride, decimal? variantThreshold)
    {
        var value = branchOverride ?? variantThreshold;
        return value is > 0 ? value : null;
    }

    /// <summary>Weighted average cost after an entry (INV-01 RN-4). With on_hand at or below zero the new average is the entry cost.</summary>
    /// <param name="onHand">on_hand before the entry.</param>
    /// <param name="avgCost">Average cost before the entry.</param>
    /// <param name="quantity">Quantity entering.</param>
    /// <param name="unitCost">Unit cost of the entry.</param>
    /// <returns>The new average cost, rounded to four decimals.</returns>
    public static decimal WeightedAverage(decimal onHand, decimal avgCost, decimal quantity, decimal unitCost) =>
        onHand <= 0
            ? Round4(unitCost)
            : Round4(((onHand * avgCost) + (quantity * unitCost)) / (onHand + quantity));

    /// <summary>Rounds a monetary value to four decimals, away from zero.</summary>
    /// <param name="value">The value to round.</param>
    /// <returns>The rounded value.</returns>
    public static decimal Round4(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);

    /// <summary>True when on_hand is at or below the effective threshold (the stock list filter and the reorder list).</summary>
    /// <param name="variantThreshold">The threshold of the variant, if any.</param>
    /// <returns>True when the level is low.</returns>
    public bool IsLow(decimal? variantThreshold) =>
        EffectiveThreshold(LowStockThreshold, variantThreshold) is { } threshold && OnHand <= threshold;

    /// <summary>
    /// Applies a movement. Fails with INVALID_QUANTITY (zero, more than 3 decimals, sign not allowed for the type), a validation
    /// error (entry without a valid cost) or INSUFFICIENT_STOCK (D-05: it would leave the available quantity below zero and negative
    /// stock is not allowed). A failed call changes nothing.
    /// </summary>
    /// <param name="input">The movement to apply.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>What was applied, or the reason it was rejected.</returns>
    public Result<AppliedMovement> Apply(MovementInput input, DateTimeOffset now)
    {
        var quantity = input.Quantity;
        if (quantity == 0 || decimal.Round(quantity, 3) != quantity)
        {
            return StockLevelErrors.InvalidQuantity();
        }

        if (!MovementTypes.AllowsSign(input.Type, quantity))
        {
            return StockLevelErrors.SignNotAllowed(input.Type, quantity);
        }

        var previous = OnHand;
        var after = previous + quantity;
        decimal unitCost;
        var avgAfter = AvgCost;
        if (quantity > 0)
        {
            if (input.UnitCost is null or < 0)
            {
                return StockLevelErrors.UnitCostRequired();
            }

            unitCost = Round4(input.UnitCost.Value);
            avgAfter = WeightedAverage(previous, AvgCost, quantity, unitCost);
        }
        else
        {
            if (!input.AllowNegative && Available + quantity < 0)
            {
                return StockLevelErrors.InsufficientStock(-quantity, Available);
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

    /// <summary>
    /// Reserves stock for a layaway (PAG-03 RN-2): raises <c>reserved</c>, so what can be sold (<c>on_hand - reserved</c>) drops. Under the D-05 rule the
    /// reservation is rejected with INSUFFICIENT_STOCK when the available quantity does not cover it, unless <paramref name="allowNegative"/>.
    /// A failed call changes nothing.
    /// </summary>
    /// <param name="quantity">Positive quantity, at most three decimals.</param>
    /// <param name="allowNegative">Whether the variant allows negative stock.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, INVALID_QUANTITY or INSUFFICIENT_STOCK.</returns>
    public Result Reserve(decimal quantity, bool allowNegative, DateTimeOffset now)
    {
        if (quantity <= 0 || decimal.Round(quantity, 3) != quantity)
        {
            return StockLevelErrors.InvalidQuantity();
        }

        if (!allowNegative && Available < quantity)
        {
            return StockLevelErrors.InsufficientStock(quantity, Available);
        }

        Reserved += quantity;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Releases a reservation (the layaway was completed or cancelled); <c>reserved</c> never goes below zero.</summary>
    /// <param name="quantity">Positive quantity that was reserved.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or INVALID_QUANTITY for a non-positive quantity.</returns>
    public Result Release(decimal quantity, DateTimeOffset now)
    {
        if (quantity <= 0 || decimal.Round(quantity, 3) != quantity)
        {
            return StockLevelErrors.InvalidQuantity();
        }

        Reserved = Math.Max(Reserved - quantity, 0m);
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Sets or clears the branch override (INV-03). A negative value is rejected.</summary>
    /// <param name="threshold">The new override, or null to clear it; 0 disables alerts.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or a validation error for a negative value or more than three decimals.</returns>
    public Result SetThresholdOverride(decimal? threshold, DateTimeOffset now)
    {
        if (threshold is < 0 || (threshold is { } value && decimal.Round(value, 3) != value))
        {
            return StockLevelErrors.InvalidThreshold();
        }

        LowStockThreshold = threshold;
        UpdatedAt = now;
        return Result.Success();
    }
}
