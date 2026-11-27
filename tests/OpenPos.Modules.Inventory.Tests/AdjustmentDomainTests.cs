// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Inventory.Domain;
using OpenPos.SharedKernel;

namespace OpenPos.Modules.Inventory.Tests;

public sealed class AdjustmentDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static readonly AdjustmentReason Damage = AdjustmentReason.Create("DAMAGE", "Daño", ReasonDirection.Out, false);
    private static readonly AdjustmentReason Other = AdjustmentReason.Create("OTHER", "Otro", ReasonDirection.Both, true);
    private static readonly AdjustmentReason Entry = AdjustmentReason.Create("FOUND", "Hallazgo", ReasonDirection.In, false);

    private static AdjustmentLineDraft Line(decimal delta, decimal? cost = null) => new(Guid.NewGuid(), delta, cost);

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("corto", false)]
    [InlineData("         ", false)]
    [InlineData("nueve cha", false)]
    [InlineData("diez chars", true)]
    [InlineData("  diez chars  ", true)]
    public void Otro_needs_a_note_of_at_least_ten_characters(string? note, bool accepted) =>
        Other.CheckNote(note).IsSuccess.ShouldBe(accepted);

    [Fact]
    public void Other_reasons_do_not_need_a_note()
    {
        Damage.CheckNote(null).IsSuccess.ShouldBeTrue();
        Other.CheckNote("short").Error.Code.ShouldBe(ErrorCodes.ReasonRequired);
    }

    [Fact]
    public void An_out_reason_rejects_positive_deltas_and_an_in_reason_negative_ones()
    {
        Damage.AllowsDelta(-1).ShouldBeTrue();
        Damage.AllowsDelta(1).ShouldBeFalse();
        Entry.AllowsDelta(1).ShouldBeTrue();
        Entry.AllowsDelta(-1).ShouldBeFalse();
        Other.AllowsDelta(1).ShouldBeTrue();
        Other.AllowsDelta(-1).ShouldBeTrue();
    }

    [Fact]
    public void An_adjustment_needs_lines_a_valid_reason_note_and_valid_quantities()
    {
        StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, []).IsFailure.ShouldBeTrue();
        StockAdjustment.Create(null, Guid.NewGuid(), 1, Other, "corta", [Line(1)]).Error.Code.ShouldBe(ErrorCodes.ReasonRequired);
        StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, [Line(0)]).IsFailure.ShouldBeTrue();
        StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, [Line(1)]).IsFailure.ShouldBeTrue(); // direction
        StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, [Line(-1.0001m)]).IsFailure.ShouldBeTrue();
        StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, [Line(-2)]).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Posting_records_the_costs_and_value_and_is_possible_once()
    {
        var adjustment = StockAdjustment.Create(null, Guid.NewGuid(), 7, Damage, null, [Line(-2)]).Value;
        var line = adjustment.Lines[0];

        adjustment.Post(Guid.NewGuid(), Now, new Dictionary<Guid, decimal> { [line.Id] = 150m }, 300m).IsSuccess.ShouldBeTrue();

        adjustment.Status.ShouldBe(AdjustmentStatus.Posted);
        adjustment.TotalValue.ShouldBe(300m);
        line.UnitCost.ShouldBe(150m);
        adjustment.Post(null, Now, new Dictionary<Guid, decimal>(), 0m).Error.Code.ShouldBe(ErrorCodes.InvalidState);
    }

    [Fact]
    public void A_reversal_mirrors_the_lines_with_opposite_deltas_at_the_original_cost()
    {
        var original = StockAdjustment.Create(null, Guid.NewGuid(), 7, Damage, null, [Line(-2)]).Value;
        original.Post(null, Now, new Dictionary<Guid, decimal> { [original.Lines[0].Id] = 150m }, 300m);

        var reversal = StockAdjustment.CreateReversal(original, null, 8, "me equivoqué").Value;

        reversal.ReversesId.ShouldBe(original.Id);
        reversal.Lines[0].QuantityDelta.ShouldBe(2m);
        reversal.Lines[0].UnitCost.ShouldBe(150m);
        reversal.Lines[0].VariantId.ShouldBe(original.Lines[0].VariantId);
        reversal.Note!.ShouldContain("AJ-000007");
        original.MarkReversed().IsSuccess.ShouldBeTrue();
        original.Status.ShouldBe(AdjustmentStatus.Reversed);
    }

    [Fact]
    public void Only_a_posted_ordinary_adjustment_can_be_reversed()
    {
        var draft = StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, [Line(-1)]).Value;
        StockAdjustment.CreateReversal(draft, null, 2, null).Error.Code.ShouldBe(ErrorCodes.InvalidState);

        draft.Post(null, Now, new Dictionary<Guid, decimal>(), 0m);
        var reversal = StockAdjustment.CreateReversal(draft, null, 2, null).Value;
        reversal.Post(null, Now, new Dictionary<Guid, decimal>(), 0m);
        StockAdjustment.CreateReversal(reversal, null, 3, null).Error.Code.ShouldBe(ErrorCodes.InvalidState); // a reversal cannot be reversed

        draft.MarkReversed();
        StockAdjustment.CreateReversal(draft, null, 4, null).Error.Code.ShouldBe(ErrorCodes.InvalidState); // already reversed
    }

    [Theory]
    [InlineData(500_000, 500_000, false)]
    [InlineData(500_000.0001, 500_000, true)]
    [InlineData(100, 500_000, false)]
    [InlineData(1, 0, true)]
    public void Approval_is_required_strictly_above_the_threshold(double value, double threshold, bool required) =>
        InventorySettings.RequiresApproval((decimal)value, (decimal)threshold).ShouldBe(required);

    [Fact]
    public void Settings_default_to_500000_and_reject_negative_thresholds()
    {
        var settings = InventorySettings.Defaults();

        settings.AdjustmentApprovalThreshold.ShouldBe(500_000m);
        settings.SetApprovalThreshold(-1, null, Now).IsFailure.ShouldBeTrue();
        settings.SetApprovalThreshold(1_000_000, null, Now).IsSuccess.ShouldBeTrue();
        settings.AdjustmentApprovalThreshold.ShouldBe(1_000_000m);
    }

    [Fact]
    public void An_alert_is_dismissed_only_while_active_and_cleared_idempotently()
    {
        var alert = StockAlert.Trigger(Guid.NewGuid(), Guid.NewGuid(), 5m, 4m, Now);
        alert.Status.ShouldBe(AlertStatus.Active);

        alert.Dismiss(Guid.NewGuid(), Now).IsSuccess.ShouldBeTrue();
        alert.Dismiss(null, Now).Error.Code.ShouldBe(ErrorCodes.InvalidState);
        alert.Clear(Now);
        alert.Status.ShouldBe(AlertStatus.Dismissed); // a dismissed alert is not re-cleared
    }

    [Fact]
    public void A_discrepancy_is_resolved_once()
    {
        var discrepancy = StockDiscrepancy.Open(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 2m);

        discrepancy.Resolve(Guid.NewGuid(), " contado ", Now).IsSuccess.ShouldBeTrue();
        discrepancy.ResolutionNote.ShouldBe("contado");
        discrepancy.Resolve(null, null, Now).Error.Code.ShouldBe(ErrorCodes.InvalidState);
    }
}
