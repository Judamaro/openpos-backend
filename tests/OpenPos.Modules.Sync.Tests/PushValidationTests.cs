// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Tests;

/// <summary>OFF-02 RN-1 and RN-3: the envelope of a push, the order of a batch and the pull cursor.</summary>
public sealed class PushValidationTests
{
    private static readonly Guid TerminalId = Guid.NewGuid();

    private static readonly TerminalInfo Terminal = new(TerminalId, "T1", Guid.NewGuid(), "Caja 1", Guid.NewGuid(), TerminalState.Active);

    private sealed class FakeLock : IBatchLock
    {
        public Task<IAsyncDisposable> AcquireAsync(Guid terminalId, CancellationToken cancellationToken) => Task.FromResult(Substitute.For<IAsyncDisposable>());
    }

    private sealed class FakeExecutor(Func<ValidOperation, ExecutionOutcome> run) : ISyncOperationExecutor
    {
        public Task<ExecutionOutcome> ExecuteAsync(BatchContext batch, ValidOperation operation, CancellationToken cancellationToken) => Task.FromResult(run(operation));
    }

    private static PushCommandHandler Handler(ISyncOperationExecutor? executor = null)
    {
        var terminals = Substitute.For<ITerminalDirectory>();
        terminals.ResolveByDeviceTokenAsync("token", Arg.Any<CancellationToken>()).Returns(Terminal);
        var unit = Substitute.For<OpenPos.Application.Abstractions.Persistence.IUnitOfWork>();
        unit.BeginAsync(Arg.Any<System.Data.IsolationLevel>(), Arg.Any<CancellationToken>()).Returns(Substitute.For<OpenPos.Application.Abstractions.Persistence.ITransactionScope>());
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(DateTimeOffset.UtcNow);
        return new PushCommandHandler(terminals, new FakeLock(), executor ?? new FakeExecutor(operation => new ExecutionOutcome(ExecutionKind.Applied, new OperationResult(operation.OpId, "APPLIED", null, null, null, null))), unit, Substitute.For<OpenPos.Application.Abstractions.Events.IEventBus>(), Substitute.For<IAuditLog>(), clock);
    }

    private static PushOperation Operation(Guid? id = null, string? type = "sale.completed_offline") => new(id ?? Guid.CreateVersion7(), type, DateTimeOffset.UtcNow, JsonDocument.Parse("{}").RootElement);

    private static Task<Result<PushResponse>> Send(PushCommandHandler handler, Guid? terminal, IReadOnlyList<PushOperation>? operations, string? token = "token") =>
        handler.Handle(new PushCommand(token, new PushRequest(terminal, operations)), CancellationToken.None);

    [Fact]
    public async Task Handle_WithoutADeviceToken_IsUnauthenticated()
    {
        var result = await Send(Handler(), TerminalId, [Operation()], token: null);

        Assert.Equal(ErrorCodes.Unauthenticated, result.Error.Code);
    }

    [Fact]
    public async Task Handle_ForAnotherTerminal_IsTerminalMismatch()
    {
        var result = await Send(Handler(), Guid.NewGuid(), [Operation()]);

        Assert.Equal(ErrorCodes.TerminalMismatch, result.Error.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task Handle_WithAnEmptyOrTooLongBatch_FailsValidation(int count)
    {
        var result = await Send(Handler(), TerminalId, [.. Enumerable.Range(0, count).Select(_ => Operation())]);

        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
    }

    [Fact]
    public async Task Handle_WithAnOpIdThatIsNotAUuidV7_FailsValidationNamingTheField()
    {
        var result = await Send(Handler(), TerminalId, [Operation(Guid.NewGuid())]);

        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        Assert.Contains(result.Error.Errors!, field => field.Field == "operations[0].op_id");
    }

    [Fact]
    public async Task Handle_RunsTheOperationsInOpIdOrder_AndAnswersInTheOrderSent()
    {
        var early = Guid.CreateVersion7(DateTimeOffset.UtcNow.AddHours(-2));
        var late = Guid.CreateVersion7(DateTimeOffset.UtcNow.AddHours(-1));
        var order = new List<Guid>();
        var executor = new FakeExecutor(operation =>
        {
            order.Add(operation.OpId);
            return new ExecutionOutcome(ExecutionKind.Applied, new OperationResult(operation.OpId, "APPLIED", null, null, null, null));
        });

        var result = await Send(Handler(executor), TerminalId, [Operation(late), Operation(early)]);

        Assert.Equal([early, late], order);
        Assert.Equal([late, early], result.Value.Results.Select(item => item.OpId).ToArray());
    }

    [Fact]
    public void IsUuidV7_OnlyAcceptsVersionSevenOfTheRfcVariant()
    {
        Assert.True(OperationIds.IsUuidV7(Guid.CreateVersion7()));
        Assert.False(OperationIds.IsUuidV7(Guid.NewGuid()));
        Assert.False(OperationIds.IsUuidV7(Guid.Empty));
        Assert.False(OperationIds.IsUuidV7(new Guid("0194f0c0-0000-7000-0000-000000000001")));
    }

    [Fact]
    public void SortKey_OrdersUuidV7ByCreationTime()
    {
        var ids = Enumerable.Range(0, 20).Select(index => Guid.CreateVersion7(DateTimeOffset.UtcNow.AddMinutes(-index))).ToList();

        var sorted = ids.OrderBy(OperationIds.SortKey, StringComparer.Ordinal).ToList();

        Assert.Equal(ids.AsEnumerable().Reverse(), sorted);
    }

    [Fact]
    public void PullCursor_RoundTrips_AndRejectsWhatItDidNotIssue()
    {
        var cursor = new OpenPos.Modules.Sync.Application.Pull.PullCursor("cat", DateTimeOffset.Parse("2026-12-07T10:00:00Z"), Guid.NewGuid(), "abc");

        Assert.True(OpenPos.Modules.Sync.Application.Pull.PullCursor.TryDecode(cursor.Encode(), out var decoded));
        Assert.Equal(cursor, decoded);
        Assert.True(OpenPos.Modules.Sync.Application.Pull.PullCursor.TryDecode(null, out var empty));
        Assert.Null(empty.Catalog);
        Assert.False(OpenPos.Modules.Sync.Application.Pull.PullCursor.TryDecode("not-a-cursor", out _));
    }
}
