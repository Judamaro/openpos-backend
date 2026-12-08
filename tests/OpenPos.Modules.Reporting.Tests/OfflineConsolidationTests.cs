// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Tests;

/// <summary>OFF-04: the branch filter, the dating of offline sales, their rebuild and the rule of incomplete data.</summary>
public sealed class OfflineConsolidationTests
{
    private static readonly Guid BranchA = Guid.NewGuid();
    private static readonly Guid BranchB = Guid.NewGuid();
    private static readonly BusinessCalendar Bogota = BusinessCalendar.For("America/Bogota");

    private static SaleFactRecord Sale(DateTimeOffset completedAt, bool offline, DateTimeOffset? issuedAt, DateTimeOffset? voidedAt = null)
    {
        var line = new SaleCompletedLine(Guid.NewGuid(), 1, Guid.NewGuid(), "SKU", "Name", 1m, 1000m, null, 1000m, 0m, 0m, 1000m, 0m, 1000m, []);
        var payment = new SaleCompletedPayment(Guid.NewGuid(), Guid.NewGuid(), "CASH", "Efectivo", "CASH", 1000m, null, 0m, null, "CAPTURED");
        return new SaleFactRecord(Guid.NewGuid(), "A-1", BranchA, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "COP", completedAt, voidedAt, [line], [payment], offline, issuedAt);
    }

    // ----- branch filter (RN-1) --------------------------------------------------------------------------------------------

    [Fact]
    public void Parse_WithNothingOrAll_MeansAllTheBranchesOfTheScope()
    {
        Assert.Empty(BranchSelection.Parse(null).Value);
        Assert.Empty(BranchSelection.Parse([]).Value);
        Assert.Empty(BranchSelection.Parse(["ALL"]).Value);
        Assert.Empty(BranchSelection.Parse([BranchA.ToString(), "all"]).Value);
    }

    [Fact]
    public void Parse_WithRepeatedIds_KeepsEachOnce()
    {
        var parsed = BranchSelection.Parse([BranchA.ToString(), BranchB.ToString(), BranchA.ToString()]);

        Assert.Equal([BranchA, BranchB], parsed.Value);
    }

    [Fact]
    public void Parse_WithSomethingThatIsNotAUuid_IsAValidationError()
    {
        var parsed = BranchSelection.Parse([BranchA.ToString(), "sur"]);

        Assert.True(parsed.IsFailure);
    }

    [Fact]
    public void Resolve_WithNoBranchNamed_UsesTheWholeScope()
    {
        Assert.Null(BranchSelection.Resolve([], BranchScope.Everything, "p").Value.BranchIds);
        Assert.Equal([BranchA], BranchSelection.Resolve([], new BranchScope(false, [BranchA]), "p").Value.BranchIds);
    }

    [Fact]
    public void Resolve_WithSeveralBranchesInsideTheScope_ReadsThemAll()
    {
        var selection = BranchSelection.Resolve([BranchA, BranchB], new BranchScope(false, [BranchA, BranchB]), "p").Value;

        Assert.Equal([BranchA, BranchB], selection.BranchIds);
        Assert.Equal([BranchA, BranchB], selection.Requested);
    }

    [Fact]
    public void Resolve_WithOneBranchOutsideTheScope_IsForbidden()
    {
        var resolved = BranchSelection.Resolve([BranchA, BranchB], new BranchScope(false, [BranchA]), "p");

        Assert.True(resolved.IsFailure);
        Assert.Equal(ErrorCodes.Forbidden, resolved.Error.Code);
    }

    [Fact]
    public void Resolve_WithoutAnyBranchInTheScope_IsForbidden() =>
        Assert.True(BranchSelection.Resolve([], new BranchScope(false, []), "p").IsFailure);

    // ----- dating (RN-2) -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Project_OfAnOfflineSaleSyncedThreeDaysLate_CountsOnTheDayItWasIssued()
    {
        var issued = new DateTimeOffset(2026, 3, 7, 15, 0, 0, TimeSpan.Zero);
        var synced = new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero);

        var facts = SaleFactProjector.Project(Sale(synced, true, issued), Bogota, new Dictionary<Guid, Guid?>());

        Assert.Equal(new DateOnly(2026, 3, 7), facts.Sales.Single().Date);
        Assert.Equal(new DateOnly(2026, 3, 7), facts.Payments.Single().Date);
    }

    [Fact]
    public void Project_OfAnOnlineSale_IgnoresIssuedAt()
    {
        var facts = SaleFactProjector.Project(
            Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), false, new DateTimeOffset(2026, 3, 7, 15, 0, 0, TimeSpan.Zero)),
            Bogota,
            new Dictionary<Guid, Guid?>());

        Assert.Equal(new DateOnly(2026, 3, 10), facts.Sales.Single().Date);
    }

    [Fact]
    public void Project_OfAnOfflineSaleWithoutIssuedAt_FallsBackToTheCompletion() =>
        Assert.Equal(new DateOnly(2026, 3, 10), SaleFactProjector.Project(Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), true, null), Bogota, new Dictionary<Guid, Guid?>()).Sales.Single().Date);

    [Fact]
    public void Project_UsesTheBusinessDayNotTheUtcDay()
    {
        // 2026-03-08 02:30 UTC is still 2026-03-07 in Bogota.
        var facts = SaleFactProjector.Project(Sale(DateTimeOffset.UtcNow, true, new DateTimeOffset(2026, 3, 8, 2, 30, 0, TimeSpan.Zero)), Bogota, new Dictionary<Guid, Guid?>());

        Assert.Equal(new DateOnly(2026, 3, 7), facts.Sales.Single().Date);
    }

    [Fact]
    public void ToVoid_OfAnOfflineSale_KeepsTheIssuedDayAsSaleDateAndDatesTheReversalByTheVoid()
    {
        var issued = new DateTimeOffset(2026, 3, 7, 15, 0, 0, TimeSpan.Zero);
        var facts = SaleFactProjector.Project(Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), true, issued), Bogota, new Dictionary<Guid, Guid?>());

        var (sales, payments) = SaleFactProjector.ToVoid(facts, new DateOnly(2026, 3, 11));

        Assert.Equal(new DateOnly(2026, 3, 7), sales.Single().SaleDate);
        Assert.Equal(new DateOnly(2026, 3, 11), sales.Single().VoidDate);
        Assert.Equal(new DateOnly(2026, 3, 7), payments.Single().SaleDate);
        Assert.Equal(new DateOnly(2026, 3, 11), payments.Single().VoidDate);
    }

    [Fact]
    public void From_TheVoidedEventCarriesOfflineOriginAndIssuedAt()
    {
        var issued = new DateTimeOffset(2026, 3, 7, 15, 0, 0, TimeSpan.Zero);
        var voided = new SaleVoided(Guid.NewGuid(), "A-1", BranchA, Guid.NewGuid(), Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "COP", 1m, 0m, 0m, 1m, "R", null, Guid.NewGuid(), null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, [], [], [], true, issued);

        Assert.Equal(issued, SaleFactProjector.From(voided).SaleAt);
    }

    [Fact]
    public async Task Rebuild_PutsALateOfflineSaleOnItsIssuedDay()
    {
        var issued = new DateTimeOffset(2026, 3, 7, 15, 0, 0, TimeSpan.Zero);
        var sale = Sale(new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero), true, issued);
        var source = Substitute.For<ISalesFactsSource>();
        source.StreamCompletedAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<CancellationToken>()).Returns(_ => Stream(sale));
        source.StreamVoidedAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<CancellationToken>()).Returns(_ => Stream());
        var store = Substitute.For<IFactsStore>();
        store.LoadAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(new FactSnapshot([], [], [], []));
        FactSnapshot? repaired = null;
        await store.ReplaceAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Do<FactSnapshot>(snapshot => repaired = snapshot), Arg.Any<IReadOnlyList<FactProjection>>(), Arg.Any<CancellationToken>());
        var settings = Substitute.For<IBusinessSettingsReader>();
        settings.GetAsync(Arg.Any<CancellationToken>()).Returns(new BusinessSettingsSnapshot("L", null, "1", null, null, "CO", "COP", 0, "$", "America/Bogota", "es-CO", false, RoundingMode.HalfUp, null, false, null, null, null, 1));
        var catalog = Substitute.For<ICatalogReader>();
        catalog.GetVariantsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, SellableVariant>());

        var outcome = await new FactsRebuilder(source, store, settings, catalog).VerifyAsync(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), repair: true);

        Assert.True(outcome.Value.Repaired);
        Assert.Equal(new DateOnly(2026, 3, 7), repaired!.Sales.Single().Date);
        Assert.Equal(new DateOnly(2026, 3, 7), repaired.Payments.Single().Date);
    }

    private static async IAsyncEnumerable<SaleFactRecord> Stream(params SaleFactRecord[] sales)
    {
        foreach (var sale in sales)
        {
            yield return sale;
        }

        await Task.CompletedTask;
    }

    // ----- incomplete data (RN-4) ---------------------------------------------------------------------------------------------

    [Fact]
    public void Affects_WhenTheOldestPendingOperationIsBeforeTheEndOfThePeriod_IsTrueWhateverTheStart()
    {
        var periodEnd = new DateTimeOffset(2026, 3, 11, 5, 0, 0, TimeSpan.Zero);

        // The oldest one is inside the period...
        Assert.True(IncompleteDataService.Affects(periodEnd.AddDays(-2), periodEnd));

        // ...and also when it is older than the first day of the period: newer queued operations may still belong to it.
        Assert.True(IncompleteDataService.Affects(periodEnd.AddDays(-40), periodEnd));
    }

    [Fact]
    public void Affects_WhenThePeriodClosedBeforeTheOldestPendingOperation_IsFalse()
    {
        var periodEnd = new DateTimeOffset(2026, 3, 11, 5, 0, 0, TimeSpan.Zero);

        Assert.False(IncompleteDataService.Affects(periodEnd, periodEnd));
        Assert.False(IncompleteDataService.Affects(periodEnd.AddHours(1), periodEnd));
        Assert.False(IncompleteDataService.Affects(null, periodEnd));
    }

    [Fact]
    public async Task Find_ListsOnlyTheTerminalsThatCanStillChangeThePeriod()
    {
        var late = Guid.NewGuid();
        var terminals = Substitute.For<ITerminalSyncStatusReader>();
        var now = new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        terminals.ListActiveAsync(Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<CancellationToken>()).Returns(
            (IReadOnlyList<TerminalSyncInfo>)
            [
                new TerminalSyncInfo(late, "T1", Guid.NewGuid(), BranchA, now, 4, now.AddDays(-2)),
                new TerminalSyncInfo(Guid.NewGuid(), "T2", Guid.NewGuid(), BranchB, now, 0, null),
                new TerminalSyncInfo(Guid.NewGuid(), "T3", Guid.NewGuid(), BranchB, now, 1, now.AddDays(5)),
            ]);

        var incomplete = await new IncompleteDataService(terminals).FindAsync(null, now.AddDays(1), CancellationToken.None);

        var item = Assert.Single(incomplete);
        Assert.Equal((BranchA, late, 4, now.AddDays(-2)), (item.BranchId, item.TerminalId, item.PendingOperations, item.OldestPendingAt));
    }

    [Fact]
    public void Note_IsNullWhenTheReportIsCompleteAndNamesTheTerminalOtherwise()
    {
        var terminal = Guid.NewGuid();

        Assert.Null(IncompleteDataService.Note([]));
        Assert.Contains(terminal.ToString(), IncompleteDataService.Note([new IncompleteDataDto(BranchA, terminal, 3, new DateTimeOffset(2026, 3, 7, 15, 0, 0, TimeSpan.Zero))]));
    }

    [Fact]
    public void BranchStatus_TakesTheOldestLastSeenTheSumAndTheOldestPending()
    {
        var now = new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        var branch = new BranchInfo(BranchA, "A", "Sucursal A", null, false, true);

        var status = SyncStatusHandler.Build(
            branch,
            [
                new TerminalSyncInfo(Guid.NewGuid(), "T1", Guid.NewGuid(), BranchA, now.AddMinutes(-1), 3, now.AddHours(-3)),
                new TerminalSyncInfo(Guid.NewGuid(), "T2", Guid.NewGuid(), BranchA, now.AddMinutes(-30), 2, now.AddHours(-1)),
            ]);

        Assert.Equal(now.AddMinutes(-30), status.LastSyncAt);
        Assert.Equal(5, status.PendingOperations);
        Assert.Equal(now.AddHours(-3), status.OldestPendingAt);
        Assert.Equal(2, status.Terminals.Count);
        Assert.Null(SyncStatusHandler.Build(branch, []).LastSyncAt);
    }
}
