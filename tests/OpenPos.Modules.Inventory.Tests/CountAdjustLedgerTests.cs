// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Tests;

/// <summary>INV-04 RN-9: a COUNT_ADJUST exit reflects reality, so the ledger engine never rejects it for lack of stock, unlike every other exit.</summary>
public sealed class CountAdjustLedgerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Branch = Guid.NewGuid();
    private static readonly Guid Variant = Guid.NewGuid();

    private readonly ICatalogReader _catalog = Substitute.For<ICatalogReader>();
    private readonly IStockLedgerStore _store = Substitute.For<IStockLedgerStore>();
    private readonly StockLedgerEngine _engine;
    private readonly StockLevel _level = StockLevel.Empty(Branch, Variant, Now);

    public CountAdjustLedgerTests()
    {
        _level.Apply(new MovementInput(MovementType.AdjustmentIn, 2, 100m, false, null), Now);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);
        _catalog.GetVariantsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, SellableVariant> { [Variant] = new(Variant, Guid.NewGuid(), null, "VAS-1", "Vaso", 3500m, 1000m, true, SellBy.Unit, "unit", false, false, false, true, false, null, null) });
        _store.LockLevelsAsync(Branch, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, StockLevel> { [Variant] = _level });
        _store.GetActiveAlertsAsync(Branch, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, StockAlert>());
        _engine = new StockLedgerEngine(_catalog, _store, Substitute.For<IEventBus>(), clock, Substitute.For<ICurrentActor>());
    }

    private Task<Result<StockPosting>> PrepareAsync(MovementType type, decimal quantity) =>
        _engine.PrepareAsync(new PostingRequest(Branch, false, [new MovementIntent(Variant, type, quantity, null, "STOCK_COUNT", Guid.NewGuid(), "COUNT", null)]), CancellationToken.None);

    [Fact]
    public async Task PrepareAsync_WithCountAdjustExitBeyondStock_IsAcceptedEvenWhenNegativeStockIsNotAllowed()
    {
        var result = await PrepareAsync(MovementType.CountAdjust, -5);

        Assert.True(result.IsSuccess);
        var applied = Assert.Single(result.Value.Movements).Applied;
        Assert.Equal(-3m, applied.BalanceAfter);
        Assert.Equal(100m, applied.UnitCost);
    }

    [Fact]
    public async Task PrepareAsync_WithAdjustmentOutBeyondStock_StillReturnsInsufficientStock()
    {
        var result = await PrepareAsync(MovementType.AdjustmentOut, -5);

        Assert.Equal(ErrorCodes.InsufficientStock, result.Error.Code);
    }

    [Fact]
    public async Task PrepareAsync_WithTransferOutBeyondStock_StillReturnsInsufficientStock()
    {
        var result = await PrepareAsync(MovementType.TransferOut, -5);

        Assert.Equal(ErrorCodes.InsufficientStock, result.Error.Code);
    }

    [Fact]
    public async Task PrepareAsync_WithCountAdjustEntry_UsesTheCurrentAverageAndKeepsIt()
    {
        var result = await PrepareAsync(MovementType.CountAdjust, 3);

        var applied = Assert.Single(result.Value.Movements).Applied;
        Assert.Equal(100m, applied.UnitCost);
        Assert.Equal(100m, applied.AvgCostAfter);
        Assert.Equal(5m, applied.BalanceAfter);
    }

    [Fact]
    public void IgnoresNegativeStockRule_OnlyHoldsForCountAdjust()
    {
        Assert.True(MovementTypes.IgnoresNegativeStockRule(MovementType.CountAdjust));
        Assert.All(
            Enum.GetValues<MovementType>().Where(type => type != MovementType.CountAdjust),
            type => Assert.False(MovementTypes.IgnoresNegativeStockRule(type)));
    }
}
