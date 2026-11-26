// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.IntegrationTests.Probe;
using OpenPos.SharedKernel;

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

        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")).ShouldBe(1);
        (await ScalarAsync<string>("SELECT type FROM platform.outbox")).ShouldBe("test.happened");
        (await ScalarAsync<int>("SELECT schema_version FROM platform.outbox")).ShouldBe(1);
        (await ScalarAsync<string>("SELECT payload ->> 'message' FROM platform.outbox")).ShouldBe("hello");
        (await ScalarAsync<object>("SELECT dispatched_at FROM platform.outbox")).ShouldBeNull();
        actorId.ShouldNotBe(Guid.Empty);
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

        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")).ShouldBe(0);
    }

    [Fact]
    public async Task A_failed_command_leaves_neither_event_nor_audit_entry_and_a_successful_one_leaves_both()
    {
        var failed = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("failed", Fail: true)));
        failed.IsFailure.ShouldBeTrue();
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log")).ShouldBe(0);

        await Should.ThrowAsync<InvalidOperationException>(() =>
            WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishThenThrowCommand("thrown"))));
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")).ShouldBe(0);

        var ok = await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("ok", Fail: false)));
        ok.IsSuccess.ShouldBeTrue();
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log")).ShouldBe(1);
    }

    [Fact]
    public async Task Processor_delivers_to_the_handler_marks_the_event_dispatched_and_does_not_redeliver()
    {
        await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("one", Fail: false)));
        await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("two", Fail: false)));

        (await ProcessAsync()).ShouldBe(2);

        Events.Handled.ShouldBe(["one", "two"], ignoreOrder: true);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE dispatched_at IS NOT NULL")).ShouldBe(2);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.inbox")).ShouldBe(2);
        (await ProcessAsync()).ShouldBe(0);
        Events.Handled.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Inbox_makes_consumption_idempotent_when_an_event_is_redelivered()
    {
        await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("once", Fail: false)));
        await ProcessAsync();

        await ExecuteSqlAsync("UPDATE platform.outbox SET dispatched_at = NULL"); // simulate a crash after the handler ran
        (await ProcessAsync()).ShouldBe(1);

        Events.Handled.ShouldBe(["once"]);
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

        (await ProcessAsync()).ShouldBe(1);

        Events.Handled.ShouldBe(["good"]);
        Events.ExplodeCalls.ShouldBe(1);
        (await ScalarAsync<int>("SELECT attempts FROM platform.outbox WHERE type = 'test.exploded'")).ShouldBe(1);
        (await ScalarAsync<string>("SELECT last_error FROM platform.outbox WHERE type = 'test.exploded'"))!.ShouldContain("boom from handler");
        (await ScalarAsync<object>("SELECT dispatched_at FROM platform.outbox WHERE type = 'test.exploded'")).ShouldBeNull();
        (await ScalarAsync<bool>("SELECT next_attempt_at > now() FROM platform.outbox WHERE type = 'test.exploded'")).ShouldBeTrue();

        // Backoff: the failing event is not retried immediately.
        (await ProcessAsync()).ShouldBe(0);
        Events.ExplodeCalls.ShouldBe(1);

        // Once the backoff elapses it is retried.
        await ExecuteSqlAsync("UPDATE platform.outbox SET next_attempt_at = now() - interval '1 second' WHERE type = 'test.exploded'");
        (await ProcessAsync()).ShouldBe(0);
        Events.ExplodeCalls.ShouldBe(2);
        (await ScalarAsync<int>("SELECT attempts FROM platform.outbox WHERE type = 'test.exploded'")).ShouldBe(2);
    }

    [Fact]
    public async Task Concurrent_processors_never_deliver_the_same_event_twice()
    {
        for (var i = 0; i < 20; i++)
        {
            await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand($"m{i}", Fail: false)));
        }

        var counts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(ProcessAsync)));

        counts.Sum().ShouldBe(20);
        Events.Handled.Count.ShouldBe(20);
        Events.Handled.Distinct().Count().ShouldBe(20);
    }
}
