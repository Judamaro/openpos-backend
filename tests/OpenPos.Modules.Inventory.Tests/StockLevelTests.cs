// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Inventory.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Inventory.Tests;

public sealed class StockLevelTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static StockLevel NewLevel() => StockLevel.Empty(Guid.NewGuid(), Guid.NewGuid(), Now);

    private static AppliedMovement Entry(StockLevel level, decimal quantity, decimal cost, decimal? threshold = null, MovementType type = MovementType.AdjustmentIn) =>
        level.Apply(new MovementInput(type, quantity, cost, false, threshold), Now).Value;

    private static Result<AppliedMovement> Exit(StockLevel level, decimal quantity, bool allowNegative = false, decimal? threshold = null, MovementType type = MovementType.Sale) =>
        level.Apply(new MovementInput(type, -quantity, null, allowNegative, threshold), Now);

    // ---- weighted average cost (INV-01 RN-4) ----

    [Fact]
    public void First_entry_sets_the_average_to_its_cost()
    {
        var level = NewLevel();
        Entry(level, 10, 100m);

        level.OnHand.ShouldBe(10m);
        level.AvgCost.ShouldBe(100m);
    }

    [Fact]
    public void Successive_entries_weight_the_average()
    {
        var level = NewLevel();
        Entry(level, 10, 100m);
        Entry(level, 10, 200m);
        level.AvgCost.ShouldBe(150m);

        Entry(level, 5, 300m); // (20 * 150 + 5 * 300) / 25
        level.AvgCost.ShouldBe(180m);
        level.OnHand.ShouldBe(25m);
    }

    [Fact]
    public void Exits_use_the_current_average_and_leave_it_unchanged()
    {
        var level = NewLevel();
        Entry(level, 10, 100m);
        Entry(level, 10, 200m);

        var sale = Exit(level, 4).Value;

        sale.UnitCost.ShouldBe(150m);
        level.AvgCost.ShouldBe(150m);
        level.OnHand.ShouldBe(16m);
    }

    [Fact]
    public void The_average_is_rounded_to_four_decimals()
    {
        var level = NewLevel();
        Entry(level, 1, 100m);
        Entry(level, 2, 100.0001m); // (100 + 200.0002) / 3 = 100.0000666...

        level.AvgCost.ShouldBe(100.0001m);
    }

    [Fact]
    public void With_on_hand_at_zero_the_new_average_is_the_entry_cost()
    {
        var level = NewLevel();
        Entry(level, 10, 100m);
        Exit(level, 10).IsSuccess.ShouldBeTrue();
        level.OnHand.ShouldBe(0m);
        level.AvgCost.ShouldBe(100m); // an exit never changes the average

        Entry(level, 4, 50m);

        level.AvgCost.ShouldBe(50m);
    }

    [Fact]
    public void With_negative_on_hand_the_new_average_is_the_entry_cost_too()
    {
        var level = NewLevel();
        Entry(level, 2, 100m);
        Exit(level, 5, allowNegative: true).IsSuccess.ShouldBeTrue();
        level.OnHand.ShouldBe(-3m);

        Entry(level, 5, 80m);

        level.OnHand.ShouldBe(2m);
        level.AvgCost.ShouldBe(80m);
    }

    [Fact]
    public void An_entry_without_a_valid_cost_is_rejected_and_changes_nothing()
    {
        var level = NewLevel();

        level.Apply(new MovementInput(MovementType.AdjustmentIn, 5, null, false, null), Now).IsFailure.ShouldBeTrue();
        level.Apply(new MovementInput(MovementType.AdjustmentIn, 5, -1m, false, null), Now).IsFailure.ShouldBeTrue();
        level.OnHand.ShouldBe(0m);
    }

    // ---- negative stock (D-05) ----

    [Fact]
    public void An_exit_beyond_the_available_quantity_is_rejected_when_negative_stock_is_not_allowed()
    {
        var level = NewLevel();
        Entry(level, 3, 10m);

        var result = Exit(level, 4);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.InsufficientStock);
        level.OnHand.ShouldBe(3m);
    }

    [Fact]
    public void Selling_exactly_the_available_quantity_is_allowed()
    {
        var level = NewLevel();
        Entry(level, 3, 10m);

        Exit(level, 3).IsSuccess.ShouldBeTrue();
        level.OnHand.ShouldBe(0m);
    }

    [Fact]
    public void Negative_stock_is_accepted_when_allowed_and_reports_the_shortfall()
    {
        var level = NewLevel();
        Entry(level, 3, 10m);

        var applied = Exit(level, 5, allowNegative: true).Value;

        level.OnHand.ShouldBe(-2m);
        applied.BalanceAfter.ShouldBe(-2m);
        applied.NegativeShortfall.ShouldBe(2m);
    }

    [Fact]
    public void The_shortfall_of_an_exit_from_an_already_negative_balance_is_the_whole_quantity()
    {
        var level = NewLevel();
        Exit(level, 2, allowNegative: true);

        Exit(level, 1, allowNegative: true).Value.NegativeShortfall.ShouldBe(1m);
    }

    [Fact]
    public void Reserved_quantity_is_not_available()
    {
        var level = NewLevel();
        Entry(level, 5, 10m);
        typeof(StockLevel).GetProperty(nameof(StockLevel.Reserved))!.SetValue(level, 3m);

        level.Available.ShouldBe(2m);
        Exit(level, 3).Error.Code.ShouldBe(ErrorCodes.InsufficientStock);
        Exit(level, 2).IsSuccess.ShouldBeTrue();
    }

    // ---- threshold crossings (INV-03) ----

    [Fact]
    public void Falling_from_above_to_the_threshold_raises_low_once_and_not_again_while_below()
    {
        var level = NewLevel();
        Entry(level, 6, 10m);

        Exit(level, 2, threshold: 5m).Value.Crossing.ShouldBe(ThresholdCrossing.BecameLow); // 6 -> 4
        Exit(level, 1, threshold: 5m).Value.Crossing.ShouldBe(ThresholdCrossing.None); // 4 -> 3
    }

    [Fact]
    public void Reaching_exactly_the_threshold_counts_as_low()
    {
        var level = NewLevel();
        Entry(level, 6, 10m);

        Exit(level, 1, threshold: 5m).Value.Crossing.ShouldBe(ThresholdCrossing.BecameLow); // 6 -> 5
    }

    [Fact]
    public void Rising_back_above_the_threshold_replenishes_and_re_arms()
    {
        var level = NewLevel();
        Entry(level, 6, 10m);
        Exit(level, 3, threshold: 5m).Value.Crossing.ShouldBe(ThresholdCrossing.BecameLow); // 3

        Entry(level, 2, 10m, threshold: 5m).Crossing.ShouldBe(ThresholdCrossing.None); // 5: still at the threshold
        Entry(level, 1, 10m, threshold: 5m).Crossing.ShouldBe(ThresholdCrossing.Replenished); // 6
        Exit(level, 2, threshold: 5m).Value.Crossing.ShouldBe(ThresholdCrossing.BecameLow); // 4: re-armed
    }

    [Fact]
    public void Stock_that_starts_below_the_threshold_and_stays_there_raises_nothing()
    {
        var level = NewLevel();

        Entry(level, 3, 10m, threshold: 5m).Crossing.ShouldBe(ThresholdCrossing.None);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void A_null_or_zero_threshold_disables_alerts(int? threshold)
    {
        var level = NewLevel();
        Entry(level, 6, 10m);

        Exit(level, 6, threshold: threshold, allowNegative: true).Value.Crossing.ShouldBe(ThresholdCrossing.None);
    }

    [Theory]
    [InlineData(null, 5, 5)]
    [InlineData(2, 5, 2)]
    [InlineData(0, 5, null)]
    [InlineData(null, 0, null)]
    [InlineData(null, null, null)]
    public void The_branch_override_wins_over_the_variant_threshold(int? branch, int? variant, int? expected) =>
        StockLevel.EffectiveThreshold(branch, variant).ShouldBe(expected);

    // ---- input rules ----

    [Fact]
    public void Quantity_must_be_non_zero_with_at_most_three_decimals()
    {
        var level = NewLevel();

        level.Apply(new MovementInput(MovementType.AdjustmentIn, 0, 1m, false, null), Now).Error.Code.ShouldBe(ErrorCodes.InvalidQuantity);
        level.Apply(new MovementInput(MovementType.AdjustmentIn, 1.0001m, 1m, false, null), Now).Error.Code.ShouldBe(ErrorCodes.InvalidQuantity);
        level.Apply(new MovementInput(MovementType.AdjustmentIn, 1.001m, 1m, false, null), Now).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(MovementType.Sale, 1)]
    [InlineData(MovementType.AdjustmentOut, 1)]
    [InlineData(MovementType.SaleVoid, -1)]
    [InlineData(MovementType.Initial, -1)]
    public void The_sign_must_match_the_movement_type(MovementType type, int sign)
    {
        var level = NewLevel();
        Entry(level, 10, 10m);

        level.Apply(new MovementInput(type, sign, 10m, true, null), Now).Error.Code.ShouldBe(ErrorCodes.InvalidQuantity);
        level.OnHand.ShouldBe(10m);
    }

    [Fact]
    public void A_count_adjustment_may_go_either_way()
    {
        var level = NewLevel();
        Entry(level, 10, 10m);

        level.Apply(new MovementInput(MovementType.CountAdjust, -2, null, false, null), Now).IsSuccess.ShouldBeTrue();
        level.Apply(new MovementInput(MovementType.CountAdjust, 5, 10m, false, null), Now).IsSuccess.ShouldBeTrue();
        level.OnHand.ShouldBe(13m);
    }

    [Fact]
    public void The_branch_threshold_override_is_validated()
    {
        var level = NewLevel();

        level.SetThresholdOverride(-1, Now).IsFailure.ShouldBeTrue();
        level.SetThresholdOverride(2.5m, Now).IsSuccess.ShouldBeTrue();
        level.LowStockThreshold.ShouldBe(2.5m);
        level.SetThresholdOverride(null, Now).IsSuccess.ShouldBeTrue();
        level.LowStockThreshold.ShouldBeNull();
    }

    // ---- invariant: on_hand is the sum of the accepted movements ----

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void On_hand_equals_the_sum_of_the_accepted_movements_and_every_balance_follows_the_previous_one(int seed)
    {
        var random = new Random(seed);
        var level = NewLevel();
        var sum = 0m;
        var previousBalance = 0m;

        for (var i = 0; i < 500; i++)
        {
            var quantity = random.Next(1, 20) + (random.Next(0, 4) * 0.25m);
            var isEntry = random.Next(0, 2) == 0;
            var allowNegative = random.Next(0, 5) == 0;
            var result = isEntry
                ? level.Apply(new MovementInput(MovementType.AdjustmentIn, quantity, random.Next(0, 500), false, 5m), Now)
                : level.Apply(new MovementInput(MovementType.AdjustmentOut, -quantity, null, allowNegative, 5m), Now);

            if (result.IsFailure)
            {
                result.Error.Code.ShouldBe(ErrorCodes.InsufficientStock);
                level.OnHand.ShouldBe(sum);
                continue;
            }

            sum += result.Value.Quantity;
            result.Value.PreviousOnHand.ShouldBe(previousBalance);
            result.Value.BalanceAfter.ShouldBe(previousBalance + result.Value.Quantity);
            previousBalance = result.Value.BalanceAfter;
            level.OnHand.ShouldBe(sum);
        }
    }
}
