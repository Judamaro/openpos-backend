// SPDX-License-Identifier: AGPL-3.0-or-later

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
    public void CheckNote_WithOtherReason_RequiresAtLeastTenCharacters(string? note, bool accepted) =>
        Assert.Equal(accepted, Other.CheckNote(note).IsSuccess);

    [Fact]
    public void CheckNote_WithReasonThatNeedsNoNote_ReturnsSuccessOrReasonRequired()
    {
        Assert.True(Damage.CheckNote(null).IsSuccess);
        Assert.Equal(ErrorCodes.ReasonRequired, Other.CheckNote("short").Error.Code);
    }

    [Fact]
    public void AllowsDelta_WithReasonDirection_RejectsTheOppositeSign()
    {
        Assert.True(Damage.AllowsDelta(-1));
        Assert.False(Damage.AllowsDelta(1));
        Assert.True(Entry.AllowsDelta(1));
        Assert.False(Entry.AllowsDelta(-1));
        Assert.True(Other.AllowsDelta(1));
        Assert.True(Other.AllowsDelta(-1));
    }

    [Fact]
    public void Create_WithInvalidLinesNoteOrQuantities_ReturnsFailure()
    {
        Assert.True(StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, []).IsFailure);
        Assert.Equal(ErrorCodes.ReasonRequired, StockAdjustment.Create(null, Guid.NewGuid(), 1, Other, "corta", [Line(1)]).Error.Code);
        Assert.True(StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, [Line(0)]).IsFailure);
        Assert.True(StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, [Line(1)]).IsFailure); // direction
        Assert.True(StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, [Line(-1.0001m)]).IsFailure);
        Assert.True(StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, [Line(-2)]).IsSuccess);
    }

    [Fact]
    public void Post_WithDraft_RecordsCostsAndValueAndIsPossibleOnce()
    {
        var adjustment = StockAdjustment.Create(null, Guid.NewGuid(), 7, Damage, null, [Line(-2)]).Value;
        var line = adjustment.Lines[0];

        Assert.True(adjustment.Post(Guid.NewGuid(), Now, new Dictionary<Guid, decimal> { [line.Id] = 150m }, 300m).IsSuccess);

        Assert.Equal(AdjustmentStatus.Posted, adjustment.Status);
        Assert.Equal(300m, adjustment.TotalValue);
        Assert.Equal(150m, line.UnitCost);
        Assert.Equal(ErrorCodes.InvalidState, adjustment.Post(null, Now, new Dictionary<Guid, decimal>(), 0m).Error.Code);
    }

    [Fact]
    public void CreateReversal_WithPostedAdjustment_MirrorsLinesWithOppositeDeltas()
    {
        var original = StockAdjustment.Create(null, Guid.NewGuid(), 7, Damage, null, [Line(-2)]).Value;
        original.Post(null, Now, new Dictionary<Guid, decimal> { [original.Lines[0].Id] = 150m }, 300m);

        var reversal = StockAdjustment.CreateReversal(original, null, 8, "me equivoqué").Value;

        Assert.Equal(original.Id, reversal.ReversesId);
        Assert.Equal(2m, reversal.Lines[0].QuantityDelta);
        Assert.Equal(150m, reversal.Lines[0].UnitCost);
        Assert.Equal(original.Lines[0].VariantId, reversal.Lines[0].VariantId);
        Assert.Contains("AJ-000007", reversal.Note!);
        Assert.True(original.MarkReversed().IsSuccess);
        Assert.Equal(AdjustmentStatus.Reversed, original.Status);
    }

    [Fact]
    public void CreateReversal_WithDraftReversalOrReversed_ReturnsInvalidState()
    {
        var draft = StockAdjustment.Create(null, Guid.NewGuid(), 1, Damage, null, [Line(-1)]).Value;
        Assert.Equal(ErrorCodes.InvalidState, StockAdjustment.CreateReversal(draft, null, 2, null).Error.Code);

        draft.Post(null, Now, new Dictionary<Guid, decimal>(), 0m);
        var reversal = StockAdjustment.CreateReversal(draft, null, 2, null).Value;
        reversal.Post(null, Now, new Dictionary<Guid, decimal>(), 0m);
        Assert.Equal(ErrorCodes.InvalidState, StockAdjustment.CreateReversal(reversal, null, 3, null).Error.Code); // a reversal cannot be reversed

        draft.MarkReversed();
        Assert.Equal(ErrorCodes.InvalidState, StockAdjustment.CreateReversal(draft, null, 4, null).Error.Code); // already reversed
    }

    [Theory]
    [InlineData(500_000, 500_000, false)]
    [InlineData(500_000.0001, 500_000, true)]
    [InlineData(100, 500_000, false)]
    [InlineData(1, 0, true)]
    public void RequiresApproval_WithValueAndThreshold_IsTrueOnlyStrictlyAbove(double value, double threshold, bool required) =>
        Assert.Equal(required, InventorySettings.RequiresApproval((decimal)value, (decimal)threshold));

    [Fact]
    public void SetApprovalThreshold_WithNegativeValue_ReturnsFailureAndKeepsDefault()
    {
        var settings = InventorySettings.Defaults();

        Assert.Equal(500_000m, settings.AdjustmentApprovalThreshold);
        Assert.True(settings.SetApprovalThreshold(-1, null, Now).IsFailure);
        Assert.True(settings.SetApprovalThreshold(1_000_000, null, Now).IsSuccess);
        Assert.Equal(1_000_000m, settings.AdjustmentApprovalThreshold);
    }

    [Fact]
    public void Dismiss_WithNonActiveAlert_ReturnsInvalidState()
    {
        var alert = StockAlert.Trigger(Guid.NewGuid(), Guid.NewGuid(), 5m, 4m, Now);
        Assert.Equal(AlertStatus.Active, alert.Status);

        Assert.True(alert.Dismiss(Guid.NewGuid(), Now).IsSuccess);
        Assert.Equal(ErrorCodes.InvalidState, alert.Dismiss(null, Now).Error.Code);
        alert.Clear(Now);
        Assert.Equal(AlertStatus.Dismissed, alert.Status); // a dismissed alert is not re-cleared
    }

    [Fact]
    public void Resolve_WhenCalledTwice_ReturnsInvalidStateTheSecondTime()
    {
        var discrepancy = StockDiscrepancy.Open(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 2m);

        Assert.True(discrepancy.Resolve(Guid.NewGuid(), " contado ", Now).IsSuccess);
        Assert.Equal("contado", discrepancy.ResolutionNote);
        Assert.Equal(ErrorCodes.InvalidState, discrepancy.Resolve(null, null, Now).Error.Code);
    }
}
