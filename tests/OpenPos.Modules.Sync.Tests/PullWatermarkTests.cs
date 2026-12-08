// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Tests;

/// <summary>OFF-02 RN-12: the pull never returns (nor moves its cursor past) what changed inside the safety lag, which may belong to a transaction that has not committed.</summary>
public sealed class PullWatermarkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private static readonly TerminalInfo Terminal = new(Guid.NewGuid(), "T1", Guid.NewGuid(), "Caja 1", Guid.NewGuid(), TerminalState.Active);

    [Fact]
    public async Task Handle_AsksBothFeedsForRowsUpToNowMinusTheLag()
    {
        var terminals = Substitute.For<ITerminalDirectory>();
        terminals.ResolveByDeviceTokenAsync("token", Arg.Any<CancellationToken>()).Returns(Terminal);
        var catalog = Substitute.For<ICatalogSnapshotReader>();
        catalog.GetPageAsync(Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>())
            .Returns(new CatalogSnapshotPage([], [], null, false, null));
        var feed = Substitute.For<ICustomerChangeFeed>();
        feed.ListChangedAsync(Arg.Any<DateTimeOffset?>(), Arg.Any<Guid?>(), Arg.Any<int>(), Arg.Any<DateTimeOffset?>(), Arg.Any<CancellationToken>())
            .Returns(new SyncCustomerPage([], false));
        var watermark = Substitute.For<IPullWatermark>();
        watermark.SafetyLag.Returns(TimeSpan.FromSeconds(5));
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);
        var handler = new OpenPos.Modules.Sync.Application.Pull.PullHandler(
            terminals, catalog, feed, Substitute.For<IBusinessSettingsReader>(), Substitute.For<IPaymentMethodCatalog>(), Substitute.For<IOfflineUserDirectory>(), watermark, clock);

        var result = await handler.Handle(new OpenPos.Modules.Sync.Application.Pull.PullQuery("token", null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var upTo = Now.AddSeconds(-5);
        await catalog.Received(1).GetPageAsync(null, Arg.Any<int>(), upTo, Arg.Any<CancellationToken>());
        await feed.Received(1).ListChangedAsync(null, null, Arg.Any<int>(), upTo, Arg.Any<CancellationToken>());
    }
}
