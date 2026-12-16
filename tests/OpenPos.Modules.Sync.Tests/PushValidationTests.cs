// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Tests;

/// <summary>OFF-02 RN-1 and RN-3: the envelope of a push, the order of a batch and the pull cursor.</summary>
public sealed class PushValidationTests
{
    private static readonly Guid TerminalId = Guid.NewGuid();

    private static readonly TerminalInfo Terminal = new(TerminalId, "T1", Guid.NewGuid(), "Caja 1", Guid.NewGuid(), TerminalState.Active);

    private sealed class FakeLock(bool available = true) : IBatchLock
    {
        public Task<IAsyncDisposable?> AcquireAsync(Guid terminalId, CancellationToken cancellationToken) =>
            Task.FromResult<IAsyncDisposable?>(available ? Substitute.For<IAsyncDisposable>() : null);
    }

    private sealed class FakeExecutor(Func<ValidOperation, ExecutionOutcome> run) : ISyncOperationExecutor
    {
        public Task<ExecutionOutcome> ExecuteAsync(BatchContext batch, ValidOperation operation, CancellationToken cancellationToken) => Task.FromResult(run(operation));
    }

    private static PushCommandHandler Handler(ISyncOperationExecutor? executor = null, ITerminalDirectory? directory = null, IBatchLock? batchLock = null, OpenPos.Application.Abstractions.Events.IEventBus? events = null)
    {
        var terminals = directory ?? Substitute.For<ITerminalDirectory>();
        if (directory is null)
        {
            terminals.ResolveByDeviceTokenAsync("token", Arg.Any<CancellationToken>()).Returns(Terminal);
            terminals.GetAsync(TerminalId, Arg.Any<CancellationToken>()).Returns(Terminal);
        }

        var unit = Substitute.For<OpenPos.Application.Abstractions.Persistence.IUnitOfWork>();
        unit.BeginAsync(Arg.Any<System.Data.IsolationLevel>(), Arg.Any<CancellationToken>()).Returns(Substitute.For<OpenPos.Application.Abstractions.Persistence.ITransactionScope>());
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(DateTimeOffset.UtcNow);
        return new PushCommandHandler(terminals, batchLock ?? new FakeLock(), executor ?? new FakeExecutor(operation => new ExecutionOutcome(ExecutionKind.Applied, new OperationResult(operation.OpId, "APPLIED", null, null, null, null))), unit, events ?? Substitute.For<OpenPos.Application.Abstractions.Events.IEventBus>(), Substitute.For<IAuditLog>(), clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<PushCommandHandler>.Instance);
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

    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

    private static PushOperation Customer(Guid opId, Guid customerId) =>
        new(opId, "customer.created_offline", DateTimeOffset.UtcNow, Json(new { customer = new { id = customerId, name = "Ana" } }));

    private static PushOperation SaleOf(Guid opId, Guid? customerId) =>
        new(opId, "sale.completed_offline", DateTimeOffset.UtcNow, Json(new { sale = new { id = Guid.NewGuid(), customer_id = customerId } }));

    private static ExecutionOutcome Failed(Guid opId) => OperationProcessor.Failed(opId, "boom");

    [Fact]
    public async Task Handle_ASaleOfACustomerWhoseCreationFailedInTheBatch_FailsRetryablyWithoutRunning_WhileUnrelatedOperationsContinue()
    {
        var at = DateTimeOffset.UtcNow.AddMinutes(-10);
        var customerId = Guid.NewGuid();
        var customerOp = Guid.CreateVersion7(at);
        var dependent = Guid.CreateVersion7(at.AddSeconds(1));
        var unrelated = Guid.CreateVersion7(at.AddSeconds(2));
        var anonymous = Guid.CreateVersion7(at.AddSeconds(3));
        var ran = new List<Guid>();
        var executor = new FakeExecutor(operation =>
        {
            ran.Add(operation.OpId);
            return operation.OpId == customerOp ? Failed(operation.OpId) : new ExecutionOutcome(ExecutionKind.Applied, new OperationResult(operation.OpId, "APPLIED", null, null, null, null));
        });

        var result = await Send(Handler(executor), TerminalId, [Customer(customerOp, customerId), SaleOf(dependent, customerId), SaleOf(unrelated, Guid.NewGuid()), SaleOf(anonymous, null)]);

        Assert.Equal([customerOp, unrelated, anonymous], ran);
        var results = result.Value.Results;
        Assert.Equal(ErrorCodes.OperationFailed, results[1].Error!.Code);
        Assert.Equal("REJECTED", results[1].Status);
        Assert.Equal("APPLIED", results[2].Status);
        Assert.Equal("APPLIED", results[3].Status);
    }

    [Fact]
    public async Task Handle_ASaleOfACustomerWhoseCreationWasRejectedForGood_StillRuns()
    {
        var at = DateTimeOffset.UtcNow.AddMinutes(-10);
        var customerId = Guid.NewGuid();
        var customerOp = Guid.CreateVersion7(at);
        var sale = Guid.CreateVersion7(at.AddSeconds(1));
        var ran = new List<Guid>();
        var executor = new FakeExecutor(operation =>
        {
            ran.Add(operation.OpId);
            return new ExecutionOutcome(ExecutionKind.Rejected, new OperationResult(operation.OpId, "REJECTED", null, null, null, new OperationError(ErrorCodes.CustomerInvalid, "x")));
        });

        await Send(Handler(executor), TerminalId, [Customer(customerOp, customerId), SaleOf(sale, customerId)]);

        Assert.Equal([customerOp, sale], ran);
    }

    [Fact]
    public async Task Handle_AFailureToPublishTheBatchEvents_DoesNotHideTheResults()
    {
        var events = Substitute.For<OpenPos.Application.Abstractions.Events.IEventBus>();
        events.PublishAsync(Arg.Any<OpenPos.Modules.Sync.Contracts.Events.SyncBatchProcessed>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns<Task<Guid>>(_ => throw new InvalidOperationException("outbox down"));

        var result = await Send(Handler(events: events), TerminalId, [Operation()]);

        Assert.True(result.IsSuccess);
        Assert.Equal("APPLIED", result.Value.Results[0].Status);
    }

    [Fact]
    public async Task Handle_ATerminalRevokedWhileTheBatchWaitedForTheLock_IsUnauthenticatedAndRunsNothing()
    {
        var directory = Substitute.For<ITerminalDirectory>();
        directory.ResolveByDeviceTokenAsync("token", Arg.Any<CancellationToken>()).Returns(Terminal, (TerminalInfo?)null);
        var ran = 0;
        var executor = new FakeExecutor(operation =>
        {
            ran++;
            return new ExecutionOutcome(ExecutionKind.Applied, new OperationResult(operation.OpId, "APPLIED", null, null, null, null));
        });

        var result = await Send(Handler(executor, directory), TerminalId, [Operation()]);

        Assert.Equal(ErrorCodes.Unauthenticated, result.Error.Code);
        Assert.Equal(0, ran);
    }

    [Fact]
    public async Task Handle_ASaleDeferredBecauseItsCustomerFailed_StopsTheBatchWhenTheTerminalWasRevokedMeanwhile()
    {
        var at = DateTimeOffset.UtcNow.AddMinutes(-10);
        var customerId = Guid.NewGuid();
        var customerOp = Guid.CreateVersion7(at);
        var dependent = Guid.CreateVersion7(at.AddSeconds(1));
        var directory = Substitute.For<ITerminalDirectory>();
        directory.ResolveByDeviceTokenAsync("token", Arg.Any<CancellationToken>()).Returns(Terminal);
        directory.GetAsync(TerminalId, Arg.Any<CancellationToken>()).Returns(Terminal with { Status = TerminalState.Revoked });
        var ran = new List<Guid>();
        var executor = new FakeExecutor(operation =>
        {
            ran.Add(operation.OpId);
            return Failed(operation.OpId);
        });

        var result = await Send(Handler(executor, directory), TerminalId, [Customer(customerOp, customerId), SaleOf(dependent, customerId)]);

        Assert.Equal(ErrorCodes.Unauthenticated, result.Error.Code);
        Assert.Equal([customerOp], ran);
    }

    [Fact]
    public async Task Handle_ATerminalRevokedMidBatch_StopsTheBatchAndIsUnauthenticated()
    {
        var ran = 0;
        var executor = new FakeExecutor(operation =>
        {
            var kind = ++ran == 2 ? ExecutionKind.TerminalRevoked : ExecutionKind.Applied;
            return new ExecutionOutcome(kind, new OperationResult(operation.OpId, "APPLIED", null, null, null, null));
        });

        var result = await Send(Handler(executor), TerminalId, [Operation(), Operation(), Operation()]);

        Assert.Equal(ErrorCodes.Unauthenticated, result.Error.Code);
        Assert.Equal(2, ran);
    }

    [Fact]
    public async Task Handle_WhenTheTerminalLockStaysHeld_AnswersSyncBusyWithRetryAfterAndRunsNothing()
    {
        var ran = 0;
        var executor = new FakeExecutor(operation =>
        {
            ran++;
            return new ExecutionOutcome(ExecutionKind.Applied, new OperationResult(operation.OpId, "APPLIED", null, null, null, null));
        });

        var result = await Send(Handler(executor, batchLock: new FakeLock(available: false)), TerminalId, [Operation()]);

        Assert.Equal(ErrorCodes.SyncBusy, result.Error.Code);
        Assert.NotNull(result.Error.Extensions);
        Assert.Equal(0, ran);
    }

    [Fact]
    public async Task PushGate_BoundsTheConcurrentPushes_AndFreesTheSlotOnDispose()
    {
        var gate = new PushGate(Options.Create(new SyncOptions { MaxConcurrentPushes = 1, PushQueueTimeoutSeconds = 0 }));

        var first = await gate.EnterAsync(CancellationToken.None);
        var second = await gate.EnterAsync(CancellationToken.None);
        first!.Dispose();
        first.Dispose();
        var third = await gate.EnterAsync(CancellationToken.None);
        var fourth = await gate.EnterAsync(CancellationToken.None);

        Assert.NotNull(first);
        Assert.Null(second);
        Assert.NotNull(third);
        Assert.Null(fourth);
    }

    [Fact]
    public void FindPan_FindsACardNumberInAnyStringOfThePayload_WithoutReturningItAndSkipsIds()
    {
        var payload = Json(new { sale = new { id = Guid.NewGuid(), note = "pago 4111 1111 1111 1111 ok", payments = new[] { new { reference = "abc" } } } });
        var clean = Json(new { sale = new { id = Guid.NewGuid(), note = "cliente pidió factura", payments = new[] { new { reference = "12345" } } } });

        Assert.Equal("sale.note", OpenPos.Modules.Sync.Application.SyncJson.FindPan(payload));
        Assert.Null(OpenPos.Modules.Sync.Application.SyncJson.FindPan(clean));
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
    public void TimestampMs_OrdersUuidV7ByCreationTime_AndTiesInsideTheSameMillisecond()
    {
        var at = DateTimeOffset.UtcNow;
        var ids = Enumerable.Range(0, 20).Select(index => Guid.CreateVersion7(at.AddMinutes(-index))).ToList();

        var sorted = ids.OrderBy(OperationIds.TimestampMs).ToList();

        Assert.Equal(ids.AsEnumerable().Reverse(), sorted);
        Assert.Equal(at.ToUnixTimeMilliseconds(), OperationIds.TimestampMs(Guid.CreateVersion7(at)));
        Assert.Equal(OperationIds.TimestampMs(Guid.CreateVersion7(at)), OperationIds.TimestampMs(Guid.CreateVersion7(at)));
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
