// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Push;

/// <summary>
/// Handler of <see cref="PushCommand"/> (OFF-02): validates the envelope, holds the advisory lock of the terminal, and runs the operations one by one in
/// the order of their ids, each in its own transaction. The command is not transactional: the transactions are the ones of the operations.
/// </summary>
/// <param name="terminals">Resolves the terminal of the device token.</param>
/// <param name="batchLock">The per-terminal lock.</param>
/// <param name="executor">Runs an operation in its own transaction.</param>
/// <param name="unitOfWork">The unit of work of the request, for the events of the batch.</param>
/// <param name="events">The event bus.</param>
/// <param name="audit">The audit log.</param>
/// <param name="clock">The clock.</param>
internal sealed class PushCommandHandler(
    ITerminalDirectory terminals,
    IBatchLock batchLock,
    ISyncOperationExecutor executor,
    IUnitOfWork unitOfWork,
    IEventBus events,
    IAuditLog audit,
    IClock clock) : ICommandHandler<PushCommand, PushResponse>
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(72);

    /// <inheritdoc />
    public async Task<Result<PushResponse>> Handle(PushCommand command, CancellationToken cancellationToken)
    {
        var terminal = await TerminalAccess.AuthenticateAsync(terminals, command.DeviceToken, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        var valid = Validate(command.Request);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        if (command.Request.TerminalId != terminal.Value.TerminalId)
        {
            return SyncErrors.TerminalMismatch();
        }

        var batch = new BatchContext(terminal.Value, clock.UtcNow);
        var results = new OperationResult[valid.Value.Count];
        var outcomes = new List<ExecutionOutcome>(valid.Value.Count);
        var stale = new List<DateTimeOffset>();

        await using (await batchLock.AcquireAsync(terminal.Value.TerminalId, cancellationToken))
        {
            // UUID v7 ids sort by creation time: the queue is applied in the order the cashier made it, whatever the order of the body.
            foreach (var (operation, index) in valid.Value.Select((operation, index) => (operation, index)).OrderBy(pair => OperationIds.SortKey(pair.operation.OpId), StringComparer.Ordinal))
            {
                var outcome = await executor.ExecuteAsync(batch, operation, cancellationToken);
                results[index] = outcome.Result;
                outcomes.Add(outcome);
                if (outcome.Kind != ExecutionKind.Duplicate && batch.Now - operation.ClientCreatedAt > StaleAfter)
                {
                    stale.Add(operation.ClientCreatedAt);
                }
            }

            await PublishBatchAsync(batch, outcomes, stale, cancellationToken);
        }

        return new PushResponse(results);
    }

    private static Result<IReadOnlyList<ValidOperation>> Validate(PushRequest request)
    {
        var errors = new List<FieldError>();
        if (request.TerminalId is null)
        {
            errors.Add(new FieldError("terminal_id", "required", "is required"));
        }

        if (request.Operations is not { Count: >= 1 and <= SyncLimits.MaxPushOperations } operations)
        {
            errors.Add(new FieldError("operations", "invalid", $"must have between 1 and {SyncLimits.MaxPushOperations} operations"));
            return Error.Validation(errors);
        }

        var valid = new List<ValidOperation>(operations.Count);
        for (var index = 0; index < operations.Count; index++)
        {
            var operation = operations[index];
            var path = $"operations[{index}]";
            if (operation.OpId is not { } opId || !OperationIds.IsUuidV7(opId))
            {
                errors.Add(new FieldError($"{path}.op_id", "invalid", "must be a UUID v7"));
            }

            if (string.IsNullOrWhiteSpace(operation.Type))
            {
                errors.Add(new FieldError($"{path}.type", "required", "is required"));
            }

            if (operation.ClientCreatedAt is null)
            {
                errors.Add(new FieldError($"{path}.client_created_at", "required", "is required"));
            }

            if (operation.OpId is { } id && operation.Type is { } type && operation.ClientCreatedAt is { } createdAt)
            {
                valid.Add(new ValidOperation(id, type, createdAt, operation.Payload ?? default));
            }
        }

        return errors.Count > 0 ? Error.Validation(errors) : Result<IReadOnlyList<ValidOperation>>.Success(valid);
    }

    private async Task PublishBatchAsync(BatchContext batch, List<ExecutionOutcome> outcomes, List<DateTimeOffset> stale, CancellationToken cancellationToken)
    {
        int Count(string status) => outcomes.Count(outcome => outcome.Result.Status == status);

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var terminal = batch.Terminal;
        await events.PublishAsync(
            new SyncBatchProcessed(terminal.TerminalId, terminal.BranchId, outcomes.Count, Count(SyncOperationStatus.Applied), Count(SyncOperationStatus.Duplicate), Count(SyncOperationStatus.Conflict), Count(SyncOperationStatus.Rejected)),
            terminal.BranchId,
            cancellationToken);
        if (stale.Count > 0)
        {
            var oldest = stale.Min();
            await events.PublishAsync(new SyncStaleOperationsReceived(terminal.TerminalId, terminal.BranchId, stale.Count, oldest), terminal.BranchId, cancellationToken);
            await audit.RecordAsync(
                new AuditEntry(
                    "sync.stale_operations_received",
                    "terminal",
                    terminal.TerminalId.ToString(),
                    After: new { count = stale.Count, oldest_client_created_at = oldest },
                    TerminalId: terminal.TerminalId,
                    BranchId: terminal.BranchId),
                cancellationToken);
        }

        await scope.CommitAsync(cancellationToken);
    }
}
