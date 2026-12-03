// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Tests;

public sealed class StockCountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly Guid Counter = Guid.NewGuid();

    private static StockCount Open(CountScope scope = CountScope.Full, params Guid[] variants) =>
        StockCount.Create(Guid.CreateVersion7(), Branch, 7, scope, "ciclo", variants).Value;

    private static StockCount Submitted(Guid variant, decimal counted, decimal expected)
    {
        var count = Open(CountScope.Full, variant);
        Assert.True(count.Record(variant, CountMode.Set, counted, true, expected, Counter, Now).IsSuccess);
        Assert.True(count.Submit(UncountedPolicy.Ignore, new Dictionary<Guid, decimal>(), Counter, Now).IsSuccess);
        return count;
    }

    [Fact]
    public void Format_WithNumber_PadsToSixDigits() => Assert.Equal("CNT-000007", StockCount.Format(7));

    [Fact]
    public void Create_WithPartialScopeAndNoVariants_ReturnsValidationFailure()
    {
        var created = StockCount.Create(Guid.NewGuid(), Branch, 1, CountScope.Partial, null, []);

        Assert.True(created.IsFailure);
        Assert.Equal(ErrorCodes.ValidationFailed, created.Error.Code);
    }

    [Fact]
    public void Create_WithRepeatedVariants_KeepsOneUncountedLineEach()
    {
        var variant = Guid.NewGuid();

        var count = StockCount.Create(Guid.NewGuid(), Branch, 1, CountScope.Partial, "  nota ", [variant, variant, Guid.NewGuid()]).Value;

        Assert.Equal(CountStatus.Open, count.Status);
        Assert.Equal(2, count.Lines.Count);
        Assert.All(count.Lines, line => Assert.Null(line.CountedQuantity));
        Assert.Equal("nota", count.Note);
    }

    [Fact]
    public void Record_WithSetTwice_ReplacesTheQuantityAndRetakesTheSnapshot()
    {
        var variant = Guid.NewGuid();
        var count = Open(CountScope.Full, variant);

        count.Record(variant, CountMode.Set, 9, true, 10, Counter, Now);
        count.Record(variant, CountMode.Set, 7, true, 8, Counter, Now.AddMinutes(1));

        var line = Assert.Single(count.Lines);
        Assert.Equal(7m, line.CountedQuantity);
        Assert.Equal(8m, line.ExpectedQuantity);
        Assert.Equal(-1m, line.EffectiveDifference);
    }

    [Fact]
    public void Record_WithAdd_SumsTheQuantitiesAndRetakesTheSnapshot()
    {
        var variant = Guid.NewGuid();
        var count = Open(CountScope.Full, variant);

        count.Record(variant, CountMode.Add, 1, true, 10, Counter, Now);
        count.Record(variant, CountMode.Add, 1, true, 9, Counter, Now);
        count.Record(variant, CountMode.Add, 3, true, 9, Counter, Now);

        var line = Assert.Single(count.Lines);
        Assert.Equal(5m, line.CountedQuantity);
        Assert.Equal(9m, line.ExpectedQuantity);
    }

    [Fact]
    public void Record_WithVariantOutsideTheScope_AddsALine()
    {
        var count = Open(CountScope.Partial, Guid.NewGuid());
        var other = Guid.NewGuid();

        count.Record(other, CountMode.Set, 2, true, 0, Counter, Now);

        Assert.Equal(2, count.Lines.Count);
        Assert.Equal(2, count.Lines.Single(line => line.VariantId == other).LineNo);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(1.5, true)]
    [InlineData(1.0005, false)]
    [InlineData(2000000, false)]
    public void Record_WithInvalidQuantity_ReturnsInvalidQuantityAndChangesNothing(double quantity, bool wholeUnits)
    {
        var variant = Guid.NewGuid();
        var count = Open(CountScope.Full, variant);

        var result = count.Record(variant, CountMode.Set, (decimal)quantity, wholeUnits, 5, Counter, Now);

        Assert.Equal(ErrorCodes.InvalidQuantity, result.Error.Code);
        Assert.Null(count.Lines.Single().CountedQuantity);
    }

    [Fact]
    public void Record_WithDecimalQuantityForWeightItems_IsAccepted()
    {
        var variant = Guid.NewGuid();
        var count = Open(CountScope.Full, variant);

        Assert.True(count.Record(variant, CountMode.Set, 2.345m, false, 5, Counter, Now).IsSuccess);
    }

    [Fact]
    public void Record_WhenSubmitted_ReturnsCountNotEditable()
    {
        var variant = Guid.NewGuid();
        var count = Submitted(variant, 1, 1);

        Assert.Equal(ErrorCodes.CountNotEditable, count.Record(variant, CountMode.Set, 2, true, 1, Counter, Now).Error.Code);
    }

    [Fact]
    public void Submit_WithIgnore_LeavesUncountedLinesUncounted()
    {
        var counted = Guid.NewGuid();
        var skipped = Guid.NewGuid();
        var count = Open(CountScope.Partial, counted, skipped);
        count.Record(counted, CountMode.Set, 3, true, 3, Counter, Now);

        count.Submit(UncountedPolicy.Ignore, new Dictionary<Guid, decimal> { [skipped] = 4 }, Counter, Now);

        Assert.Equal(CountStatus.Submitted, count.Status);
        Assert.Null(count.Lines.Single(line => line.VariantId == skipped).CountedQuantity);
        Assert.Empty(count.LinesWithDifference());
    }

    [Fact]
    public void Submit_WithZeroInAPartialCount_CountsEveryUncountedLineAsZeroAgainstOnHand()
    {
        var skipped = Guid.NewGuid();
        var empty = Guid.NewGuid();
        var count = Open(CountScope.Partial, skipped, empty);

        count.Submit(UncountedPolicy.Zero, new Dictionary<Guid, decimal> { [skipped] = 4, [empty] = 0 }, Counter, Now);

        var zeroed = count.Lines.Single(line => line.VariantId == skipped);
        Assert.Equal(0m, zeroed.CountedQuantity);
        Assert.Equal(4m, zeroed.ExpectedQuantity);
        Assert.Equal(-4m, zeroed.EffectiveDifference);
        Assert.Equal(0m, count.Lines.Single(line => line.VariantId == empty).CountedQuantity);
    }

    [Fact]
    public void Submit_WithZeroInAFullCount_SkipsVariantsWithNoStock()
    {
        var stocked = Guid.NewGuid();
        var empty = Guid.NewGuid();
        var count = Open(CountScope.Full, stocked, empty);

        count.Submit(UncountedPolicy.Zero, new Dictionary<Guid, decimal> { [stocked] = 4, [empty] = 0 }, Counter, Now);

        Assert.Equal(0m, count.Lines.Single(line => line.VariantId == stocked).CountedQuantity);
        Assert.Null(count.Lines.Single(line => line.VariantId == empty).CountedQuantity);
    }

    [Fact]
    public void Reopen_AfterZeroPolicy_ClearsOnlyTheFilledZeros()
    {
        var counted = Guid.NewGuid();
        var filled = Guid.NewGuid();
        var count = Open(CountScope.Partial, counted, filled);
        count.Record(counted, CountMode.Set, 0, true, 2, Counter, Now);
        count.Submit(UncountedPolicy.Zero, new Dictionary<Guid, decimal> { [filled] = 5 }, Counter, Now);

        var reopened = count.Reopen();

        Assert.True(reopened.IsSuccess);
        Assert.Equal(CountStatus.Open, count.Status);
        Assert.Null(count.Uncounted);
        Assert.Null(count.Lines.Single(line => line.VariantId == filled).CountedQuantity);
        Assert.Equal(0m, count.Lines.Single(line => line.VariantId == counted).CountedQuantity);
    }

    [Fact]
    public void Reopen_WhenOpen_ReturnsCountNotEditable() =>
        Assert.Equal(ErrorCodes.CountNotEditable, Open().Reopen().Error.Code);

    [Fact]
    public void Cancel_FromOpenOrSubmitted_Succeeds_ButNotFromFinalStates()
    {
        var open = Open();
        var submitted = Submitted(Guid.NewGuid(), 1, 1);

        Assert.True(open.Cancel(Now).IsSuccess);
        Assert.True(submitted.Cancel(Now).IsSuccess);
        Assert.Equal(CountStatus.Cancelled, open.Status);
        Assert.Equal(ErrorCodes.CountNotEditable, open.Cancel(Now).Error.Code);
    }

    [Fact]
    public void Post_WithASaleAfterCounting_UsesTheSnapshotDifference()
    {
        // Scenario "Venta durante el conteo": 10 on hand, 9 counted (snapshot 10); the later sale is not counted twice.
        var variant = Guid.NewGuid();
        var count = Submitted(variant, 9, 10);
        var line = count.Lines.Single();
        var movement = Guid.NewGuid();

        var posted = count.Post(Counter, null, Now, new Dictionary<Guid, (decimal, Guid)> { [line.Id] = (1000m, movement) });

        Assert.True(posted.IsSuccess);
        Assert.Equal(CountStatus.Posted, count.Status);
        Assert.Equal(-1m, line.Difference);
        Assert.Equal(1000m, line.UnitCostAtPost);
        Assert.Equal(movement, line.MovementId);
    }

    [Fact]
    public void Post_WhenNotSubmitted_ReturnsCountNotEditable() =>
        Assert.Equal(ErrorCodes.CountNotEditable, Open().Post(Counter, null, Now, new Dictionary<Guid, (decimal, Guid)>()).Error.Code);

    [Fact]
    public void LinesWithDifference_WithEqualCountedAndExpected_SkipsTheLine()
    {
        var variant = Guid.NewGuid();
        var count = Submitted(variant, 5, 5);

        Assert.Empty(count.LinesWithDifference());
    }

    [Fact]
    public void EnsureVersion_WithStaleVersion_ReturnsVersionMismatch() =>
        Assert.Equal(ErrorCodes.VersionMismatch, Open().EnsureVersion(5).Error.Code);
}
