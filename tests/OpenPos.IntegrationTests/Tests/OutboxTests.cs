// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

public sealed class OutboxTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private Task<int> ProcessAsync() => Services.GetRequiredService<IOutboxProcessor>().ProcessPendingAsync();

    [Fact]
    public async Task Event_is_written_with_the_envelope_fields_when_the_transaction_commits()
    {
        var actorId = Guid.CreateVersion7();
        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            await sp.GetRequiredService<IEventBus>().PublishAsync(new TestHappened("hello"));
            await tx.CommitAsync();
        });

        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")));
        Assert.Equal("test.happened", (await ScalarAsync<string>("SELECT type FROM platform.outbox")));
        Assert.Equal(1, (await ScalarAsync<int>("SELECT schema_version FROM platform.outbox")));
        Assert.Equal("hello", (await ScalarAsync<string>("SELECT payload ->> 'message' FROM platform.outbox")));
        Assert.Null((await ScalarAsync<object>("SELECT dispatched_at FROM platform.outbox")));
        Assert.NotEqual(Guid.Empty, actorId);
    }

    [Fact]
    public async Task Event_is_rolled_back_together_with_the_transaction()
    {
        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            await sp.GetRequiredService<IEventBus>().PublishAsync(new TestHappened("never"));
            await tx.RollbackAsync();
        });

        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")));
    }

    [Fact]
    public async Task A_failed_command_leaves_neither_event_nor_audit_entry_and_a_successful_one_leaves_both()
    {
        var failed = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("failed", Fail: true)));
        Assert.True(failed.IsFailure);
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log")));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishThenThrowCommand("thrown"))));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")));

        var ok = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("ok", Fail: false)));
        Assert.True(ok.IsSuccess);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log")));
    }

    [Fact]
    public async Task Processor_delivers_to_the_handler_marks_the_event_dispatched_and_does_not_redeliver()
    {
        await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("one", Fail: false)));
        await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("two", Fail: false)));

        Assert.Equal(2, (await ProcessAsync()));

        Assert.Equivalent(new[] { "one", "two" }, Events.Handled);
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE dispatched_at IS NOT NULL")));
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM platform.inbox")));
        Assert.Equal(0, (await ProcessAsync()));
        Assert.Equal(2, Events.Handled.Count);
    }

    [Fact]
    public async Task Inbox_makes_consumption_idempotent_when_an_event_is_redelivered()
    {
        await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("once", Fail: false)));
        await ProcessAsync();

        await ExecuteSqlAsync("UPDATE platform.outbox SET dispatched_at = NULL"); // simulate a crash after the handler ran
        Assert.Equal(1, (await ProcessAsync()));

        Assert.Equal(new[] { "once" }, Events.Handled);
    }

    [Fact]
    public async Task A_failing_handler_rolls_back_schedules_a_retry_and_does_not_block_other_events()
    {
        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var bus = sp.GetRequiredService<IEventBus>();
            await bus.PublishAsync(new TestExploded("bad"));
            await bus.PublishAsync(new TestHappened("good"));
            await tx.CommitAsync();
        });

        Assert.Equal(1, (await ProcessAsync()));

        Assert.Equal(new[] { "good" }, Events.Handled);
        Assert.Equal(1, Events.ExplodeCalls);
        Assert.Equal(1, (await ScalarAsync<int>("SELECT attempts FROM platform.outbox WHERE type = 'test.exploded'")));
        Assert.Contains("boom from handler", (await ScalarAsync<string>("SELECT last_error FROM platform.outbox WHERE type = 'test.exploded'"))!);
        Assert.Null((await ScalarAsync<object>("SELECT dispatched_at FROM platform.outbox WHERE type = 'test.exploded'")));
        Assert.True((await ScalarAsync<bool>("SELECT next_attempt_at > now() FROM platform.outbox WHERE type = 'test.exploded'")));

        // Backoff: the failing event is not retried immediately.
        Assert.Equal(0, (await ProcessAsync()));
        Assert.Equal(1, Events.ExplodeCalls);

        // Once the backoff elapses it is retried.
        await ExecuteSqlAsync("UPDATE platform.outbox SET next_attempt_at = now() - interval '1 second' WHERE type = 'test.exploded'");
        Assert.Equal(0, (await ProcessAsync()));
        Assert.Equal(2, Events.ExplodeCalls);
        Assert.Equal(2, (await ScalarAsync<int>("SELECT attempts FROM platform.outbox WHERE type = 'test.exploded'")));
    }

    [Fact]
    public async Task Concurrent_processors_never_deliver_the_same_event_twice()
    {
        for (var i = 0; i < 20; i++)
        {
            await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand($"m{i}", Fail: false)));
        }

        var counts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(ProcessAsync)));

        Assert.Equal(20, counts.Sum());
        Assert.Equal(20, Events.Handled.Count);
        Assert.Equal(20, Events.Handled.Distinct().Count());
    }
}
