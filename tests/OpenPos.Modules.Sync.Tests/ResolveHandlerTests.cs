// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Tests;

/// <summary>OFF-03 RN-4: what resolving a CUSTOMER_DUPLICATE does to the customer, the alias and the event.</summary>
public sealed class ResolveHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly ISyncStore store = Substitute.For<ISyncStore>();
    private readonly ICustomerMerge merge = Substitute.For<ICustomerMerge>();
    private readonly IAuditLog audit = Substitute.For<IAuditLog>();
    private readonly OpenPos.Application.Abstractions.Events.IEventBus events = Substitute.For<OpenPos.Application.Abstractions.Events.IEventBus>();
    private readonly ConflictHandlers handler;
    private readonly HashSet<string> permissions = [PermissionCodes.SyncConflictsResolve, PermissionCodes.CustomersUpdate];

    public ResolveHandlerTests()
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);
        var actor = Substitute.For<ICurrentActor>();
        actor.UserId.Returns(Guid.NewGuid());
        actor.Permissions.Returns(permissions);
        merge.MergeAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<MergeContact?>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        merge.SetPhoneAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        handler = new ConflictHandlers(store, Substitute.For<ISyncConflictQueries>(), merge, actor, audit, events, clock);
    }

    private SyncConflict Duplicate(Guid existing, Guid created)
    {
        var conflict = SyncConflict.Raise(
            Guid.NewGuid(),
            SyncConflictKinds.CustomerDuplicate,
            "customer",
            created,
            Guid.NewGuid(),
            null,
            """{"id":"x","phone":"+573001112233"}""",
            $$"""{"phone_customer_id":"{{existing}}"}""");
        store.FindConflictAsync(conflict.Id, Arg.Any<CancellationToken>()).Returns(conflict);
        return conflict;
    }

    private Task<Result<SyncConflictDto>> Resolve(SyncConflict conflict, string resolution, Guid? target = null) =>
        handler.Handle(new ResolveSyncConflictCommand(conflict.Id, conflict.Version, resolution, target, "revisado"), CancellationToken.None);

    [Fact]
    public async Task A_merge_goes_to_the_existing_customer_by_default_and_leaves_an_alias()
    {
        var existing = Guid.NewGuid();
        var created = Guid.NewGuid();
        var conflict = Duplicate(existing, created);

        var result = await Resolve(conflict, SyncResolutions.Merge);

        Assert.True(result.IsSuccess);
        await merge.Received(1).MergeAsync(created, existing, new MergeContact("+573001112233", null), Arg.Any<CancellationToken>());
        store.Received(1).Add(Arg.Is<SyncIdAlias>(alias => alias.ClientId == created && alias.ServerId == existing && alias.EntityType == SyncIdAlias.CustomerType));
        Assert.Equal(existing, result.Value.MergeTargetId);
        Assert.Equal(SyncConflict.Resolved, result.Value.Status);
        await events.Received(1).PublishAsync(Arg.Any<OpenPos.Modules.Sync.Contracts.Events.SyncConflictResolved>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        await audit.Received(1).RecordAsync(Arg.Is<AuditEntry>(entry => entry.Action == "sync.conflict.resolved"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_merge_by_default_is_refused_when_the_default_customer_no_longer_holds_the_phone()
    {
        var existing = Guid.NewGuid();
        var conflict = Duplicate(existing, Guid.NewGuid());
        merge.MergeAsync(conflict.EntityId, existing, Arg.Any<MergeContact?>(), Arg.Any<CancellationToken>())
            .Returns(Error.Validation("merge_target_id", "is required: the default match no longer holds", "required"));

        var result = await Resolve(conflict, SyncResolutions.Merge);

        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        store.DidNotReceive().Add(Arg.Any<SyncIdAlias>());
        await store.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_merge_into_another_customer_uses_the_target_of_the_request()
    {
        var other = Guid.NewGuid();
        var conflict = Duplicate(Guid.NewGuid(), Guid.NewGuid());

        await Resolve(conflict, SyncResolutions.Merge, other);

        await merge.Received(1).MergeAsync(conflict.EntityId, other, null, Arg.Any<CancellationToken>());
        Assert.Equal(other, conflict.MergeTargetId);
    }

    [Fact]
    public async Task A_merge_into_a_target_the_caller_chose_is_forbidden_without_customers_update()
    {
        permissions.Remove(PermissionCodes.CustomersUpdate);
        var conflict = Duplicate(Guid.NewGuid(), Guid.NewGuid());

        var result = await Resolve(conflict, SyncResolutions.Merge, Guid.NewGuid());

        Assert.Equal(ErrorCodes.Forbidden, result.Error.Code);
        Assert.Equal(SyncConflict.Open, conflict.Status);
        await merge.DidNotReceiveWithAnyArgs().MergeAsync(default, default, default, default);
    }

    [Fact]
    public async Task A_merge_into_the_default_target_is_forbidden_without_customers_update()
    {
        permissions.Remove(PermissionCodes.CustomersUpdate);
        var conflict = Duplicate(Guid.NewGuid(), Guid.NewGuid());

        var result = await Resolve(conflict, SyncResolutions.Merge);

        Assert.Equal(ErrorCodes.Forbidden, result.Error.Code);
        Assert.Equal(SyncConflict.Open, conflict.Status);
        await merge.DidNotReceiveWithAnyArgs().MergeAsync(default, default, default, default);
    }

    [Fact]
    public async Task A_merge_leaves_an_alias_of_the_duplicate_id_that_points_at_another_customer_as_it_is()
    {
        var existing = Guid.NewGuid();
        var created = Guid.NewGuid();
        var matchedByDocument = Guid.NewGuid();
        var conflict = Duplicate(existing, created);
        store.ResolveAliasAsync(SyncIdAlias.CustomerType, created, Arg.Any<CancellationToken>()).Returns(matchedByDocument);

        Assert.True((await Resolve(conflict, SyncResolutions.Merge)).IsSuccess);

        await store.Received(1).RepointAliasesAsync(SyncIdAlias.CustomerType, created, existing, Arg.Any<CancellationToken>());
        store.DidNotReceive().Add(Arg.Any<SyncIdAlias>());
    }

    [Fact]
    public async Task A_refused_merge_fails_and_adds_no_alias_nor_event()
    {
        var conflict = Duplicate(Guid.NewGuid(), Guid.NewGuid());
        merge.MergeAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<MergeContact?>(), Arg.Any<CancellationToken>()).Returns(Error.From(ErrorCodes.MergeNotAllowed, detail: "points"));

        var result = await Resolve(conflict, SyncResolutions.Merge);

        Assert.Equal(ErrorCodes.MergeNotAllowed, result.Error.Code);
        store.DidNotReceive().Add(Arg.Any<SyncIdAlias>());
        await store.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await events.DidNotReceive().PublishAsync(Arg.Any<OpenPos.Modules.Sync.Contracts.Events.SyncConflictResolved>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Keeping_the_client_gives_the_customer_its_phone_and_a_taken_phone_fails()
    {
        var conflict = Duplicate(Guid.NewGuid(), Guid.NewGuid());

        Assert.True((await Resolve(conflict, SyncResolutions.KeepClient)).IsSuccess);
        await merge.Received(1).SetPhoneAsync(conflict.EntityId, "+573001112233", Arg.Any<CancellationToken>());

        var taken = Duplicate(Guid.NewGuid(), Guid.NewGuid());
        merge.SetPhoneAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Error.From(ErrorCodes.PhoneTaken, detail: "taken"));

        Assert.Equal(ErrorCodes.PhoneTaken, (await Resolve(taken, SyncResolutions.KeepClient)).Error.Code);
    }

    [Fact]
    public async Task Keeping_the_server_touches_no_customer()
    {
        var conflict = Duplicate(Guid.NewGuid(), Guid.NewGuid());

        Assert.True((await Resolve(conflict, SyncResolutions.KeepServer)).IsSuccess);

        await merge.DidNotReceiveWithAnyArgs().MergeAsync(default, default, default);
        await merge.DidNotReceiveWithAnyArgs().SetPhoneAsync(default, default!);
    }

    [Fact]
    public async Task A_sale_conflict_only_closes_and_never_calls_the_customer_contract()
    {
        var conflict = SyncConflict.Raise(Guid.NewGuid(), SyncConflictKinds.CustomerMissing, "sale", Guid.NewGuid(), Guid.NewGuid(), null, "{}", "{}");
        store.FindConflictAsync(conflict.Id, Arg.Any<CancellationToken>()).Returns(conflict);

        var result = await Resolve(conflict, SyncResolutions.Discard);

        Assert.True(result.IsSuccess);
        await merge.DidNotReceiveWithAnyArgs().MergeAsync(default, default, default);
    }

    [Fact]
    public async Task A_stale_version_or_an_unknown_conflict_fails()
    {
        var conflict = Duplicate(Guid.NewGuid(), Guid.NewGuid());

        var stale = await handler.Handle(new ResolveSyncConflictCommand(conflict.Id, 9, SyncResolutions.KeepServer, null, "n"), CancellationToken.None);
        var missing = await handler.Handle(new ResolveSyncConflictCommand(Guid.NewGuid(), 0, SyncResolutions.KeepServer, null, "n"), CancellationToken.None);

        Assert.Equal(ErrorCodes.VersionMismatch, stale.Error.Code);
        Assert.Equal(ErrorCodes.NotFound, missing.Error.Code);
    }
}
