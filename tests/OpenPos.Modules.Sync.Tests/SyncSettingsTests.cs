// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Tests;

public sealed class SyncSettingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Defaults_Always_UseABlockOfTwoHundred()
    {
        Assert.Equal(200, SyncSettings.Defaults().TicketBlockSize);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(200)]
    [InlineData(10000)]
    public void Update_ASizeInRange_IsApplied(int size)
    {
        var settings = SyncSettings.Defaults();
        var user = Guid.CreateVersion7();

        var result = settings.Update(size, null, user, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(size, settings.TicketBlockSize);
        Assert.Equal(user, settings.UpdatedBy);
        Assert.Equal(Now, settings.UpdatedAt);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(10001)]
    public void Update_ASizeOutOfRange_FailsAndKeepsTheValue(int size)
    {
        var settings = SyncSettings.Defaults();

        var result = settings.Update(size, null, null, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        Assert.Equal("ticket_block_size", result.Error.Errors!.Single().Field);
        Assert.Equal(200, settings.TicketBlockSize);
    }

    [Fact]
    public void Defaults_Always_RetainConflictPersonalDataFor90Days() => Assert.Equal(90, SyncSettings.Defaults().ConflictPiiRetentionDays);

    [Theory]
    [InlineData(7)]
    [InlineData(90)]
    [InlineData(3650)]
    public void Update_ARetentionInRange_IsApplied_AndKeepsTheBlockSize(int days)
    {
        var settings = SyncSettings.Defaults();

        Assert.True(settings.Update(null, days, null, Now).IsSuccess);

        Assert.Equal(days, settings.ConflictPiiRetentionDays);
        Assert.Equal(200, settings.TicketBlockSize);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(3651)]
    public void Update_ARetentionOutOfRange_FailsAndChangesNothing(int days)
    {
        var settings = SyncSettings.Defaults();

        var result = settings.Update(50, days, null, Now);

        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        Assert.Equal("conflict_pii_retention_days", result.Error.Errors!.Single().Field);
        Assert.Equal(90, settings.ConflictPiiRetentionDays);
        Assert.Equal(200, settings.TicketBlockSize);
    }

    [Fact]
    public void Update_NothingSent_KeepsTheValue()
    {
        var settings = SyncSettings.Defaults();
        settings.Update(50, null, null, Now);

        Assert.True(settings.Update(null, null, null, Now).IsSuccess);
        Assert.Equal(50, settings.TicketBlockSize);
    }

    [Fact]
    public async Task Handler_NothingStored_TreatsZeroAsTheVersionTheClientSaw_AndRejectsAnythingElse()
    {
        var store = Substitute.For<ISyncSettingsStore>();
        store.GetAsync(Arg.Any<CancellationToken>()).Returns((SyncSettings.Defaults(), false));
        store.GetForUpdateAsync(Arg.Any<CancellationToken>()).Returns(SyncSettings.Defaults());
        var actor = Substitute.For<ICurrentActor>();
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);
        var audit = Substitute.For<IAuditLog>();
        var handler = new SyncSettingsHandlers(store, actor, audit, clock);

        var stale = await handler.Handle(new UpdateSyncSettingsCommand(3, 50), CancellationToken.None);

        Assert.Equal(ErrorCodes.VersionMismatch, stale.Error.Code);
        await store.DidNotReceive().SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handler_NoFieldSent_IsAValidationError()
    {
        var handler = new SyncSettingsHandlers(Substitute.For<ISyncSettingsStore>(), Substitute.For<ICurrentActor>(), Substitute.For<IAuditLog>(), Substitute.For<IClock>());

        var result = await handler.Handle(new UpdateSyncSettingsCommand(0, null), CancellationToken.None);

        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
    }
}
