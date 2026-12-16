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
/// <param name="logger">The logger.</param>
internal sealed class PushCommandHandler(
    ITerminalDirectory terminals,
    IBatchLock batchLock,
    ISyncOperationExecutor executor,
    IUnitOfWork unitOfWork,
    IEventBus events,
    IAuditLog audit,
    IClock clock,
    ILogger<PushCommandHandler> logger) : ICommandHandler<PushCommand, PushResponse>
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(72);
    private static readonly TimeSpan BusyRetryAfter = TimeSpan.FromSeconds(5);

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

        await using var held = await batchLock.AcquireAsync(terminal.Value.TerminalId, cancellationToken);
        if (held is null)
        {
            return SyncErrors.Busy(BusyRetryAfter);
        }

        // A batch that queued behind another push may belong to a terminal that was revoked meanwhile.
        var current = await TerminalAccess.AuthenticateAsync(terminals, command.DeviceToken, cancellationToken);
        if (current.IsFailure)
        {
            return current.Error;
        }

        var batch = new BatchContext(current.Value, clock.UtcNow);
        var results = new OperationResult[valid.Value.Count];
        var outcomes = new List<ExecutionOutcome>(valid.Value.Count);
        var stale = new List<DateTimeOffset>();
        var failedCustomers = new HashSet<Guid>();
        var revoked = false;

        // UUID v7 ids carry their creation millisecond: the queue is applied in the order the cashier made it, whatever the order of the body; operations of the same
        // millisecond (their random bits say nothing) keep the order of the body. The results stay in body order.
        foreach (var (operation, index) in valid.Value.Select((operation, index) => (operation, index)).OrderBy(pair => OperationIds.TimestampMs(pair.operation.OpId)).ThenBy(pair => pair.index))
        {
            // A sale of a customer whose creation failed (retryably) earlier in this batch must wait for the customer: it would otherwise apply as CUSTOMER_MISSING.
            ExecutionOutcome outcome;
            if (operation.Type == SyncOperationTypes.SaleCompleted && failedCustomers.Count > 0 && ReadId(operation.Payload, "sale", "customer_id") is { } customerId && failedCustomers.Contains(customerId))
            {
                // The executor, which checks the revocation, is skipped: check it here (a plain read, nothing is written) so a revoked terminal still stops the batch (ADR 0017 §12).
                if (await terminals.GetAsync(batch.Terminal.TerminalId, cancellationToken) is not { IsActive: true })
                {
                    revoked = true;
                    break;
                }

                outcome = OperationProcessor.Failed(operation.OpId, "The customer of the sale could not be created yet; send the batch again");
            }
            else
            {
                outcome = await executor.ExecuteAsync(batch, operation, cancellationToken);
            }

            if (outcome.Kind == ExecutionKind.TerminalRevoked)
            {
                // The terminal was revoked mid-batch: this operation and the rest are not applied; the ones already committed stay.
                revoked = true;
                break;
            }

            results[index] = outcome.Result;
            outcomes.Add(outcome);
            if (operation.Type == SyncOperationTypes.CustomerCreated
                && outcome is { Kind: ExecutionKind.Rejected, Result.Error.Code: ErrorCodes.OperationFailed }
                && ReadId(operation.Payload, "customer", "id") is { } failedId)
            {
                failedCustomers.Add(failedId);
            }

            if (outcome.Kind != ExecutionKind.Duplicate && batch.Now - operation.ClientCreatedAt > StaleAfter)
            {
                stale.Add(operation.ClientCreatedAt);
            }
        }

        // The results are the answer and the operations are committed: a failure publishing the events of the batch must not hide them.
        try
        {
            await PublishBatchAsync(batch, outcomes, stale, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "The events of the batch of terminal {TerminalId} could not be published", batch.Terminal.TerminalId);
        }

        // The applied operations keep their events, but the terminal no longer gets their results: it is unauthenticated, as after any revocation.
        return revoked ? SyncErrors.InvalidDeviceToken() : new PushResponse(results);
    }

    private static Guid? ReadId(JsonElement payload, string document, string property) =>
        payload.ValueKind == JsonValueKind.Object
        && payload.TryGetProperty(document, out var element) && element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id)
            ? id
            : null;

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
