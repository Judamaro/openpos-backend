// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Push;

/// <summary>
/// Applies one operation of a batch inside the transaction that <see cref="ISyncOperationExecutor"/> opened for it: the document goes through the applier of
/// its module, and the record of the operation, its conflicts and its aliases are written in the same transaction (OFF-02 RN-2, RN-3).
/// </summary>
internal sealed class OperationProcessor(
    ISyncStore store,
    ICustomerSyncApplier customers,
    ISaleSyncApplier sales,
    ICashSyncApplier cash,
    ICustomerDirectory customerDirectory,
    ITerminalDirectory terminals,
    IEventBus events)
{
    private const int MaxMergeHops = 8;

    private sealed record Applied(Guid DocumentId, string EntityType, string? TicketNumber, Guid? UserId, IReadOnlyList<ConflictDraft> Conflicts);

    private sealed record ConflictDraft(string Kind, object ClientVersion, object ServerVersion);

    /// <summary>Applies the operation, or answers with the stored result when it was already processed.</summary>
    /// <param name="batch">The terminal and the instant of the batch.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome. A rejected outcome leaves nothing recorded: the executor rolls back and records it apart.</returns>
    public async Task<ExecutionOutcome> ApplyAsync(BatchContext batch, ValidOperation operation, CancellationToken cancellationToken)
    {
        // First of all: the terminal row stays share-locked until the transaction ends, so a revocation waits for this operation only (ADR 0017 §12).
        if (!await terminals.LockActiveAsync(batch.Terminal.TerminalId, cancellationToken))
        {
            return new ExecutionOutcome(
                ExecutionKind.TerminalRevoked,
                new OperationResult(operation.OpId, SyncOperationStatus.Rejected, null, null, null, new OperationError(ErrorCodes.Unauthenticated, "The terminal was revoked")));
        }

        if (await store.FindOperationAsync(operation.OpId, cancellationToken) is { } existing)
        {
            // The op_id is the key of the record for the whole installation: another terminal that sends it gets neither the stored result nor the document.
            return existing.TerminalId == batch.Terminal.TerminalId
                ? Replay(existing)
                : Rejected(operation.OpId, ErrorCodes.OpIdConflict, "The op_id was already used by another terminal");
        }

        if (SyncJson.FindPan(operation.Payload) is { } pan)
        {
            // Nothing is written and the value is not echoed: only where it was.
            return new ExecutionOutcome(
                ExecutionKind.Rejected,
                new OperationResult(operation.OpId, SyncOperationStatus.Rejected, null, null, null, new OperationError(ErrorCodes.SensitiveDataRejected, $"{pan}: must not contain a card number")));
        }

        var applied = await DispatchAsync(batch, operation, cancellationToken);
        if (applied.IsFailure)
        {
            return Rejected(operation.OpId, applied.Error.Code, DetailOf(applied.Error));
        }

        var conflicts = applied.Value.Conflicts
            .Select(draft => SyncConflict.Raise(
                operation.OpId,
                draft.Kind,
                applied.Value.EntityType,
                applied.Value.DocumentId,
                batch.Terminal.TerminalId,
                applied.Value.UserId,
                JsonSerializer.Serialize(draft.ClientVersion, SyncJson.Options),
                JsonSerializer.Serialize(draft.ServerVersion, SyncJson.Options)))
            .ToList();
        var result = new OperationResult(
            operation.OpId,
            conflicts.Count > 0 ? SyncOperationStatus.Conflict : SyncOperationStatus.Applied,
            applied.Value.DocumentId,
            applied.Value.TicketNumber,
            conflicts.Count > 0 ? conflicts[0].Id : null,
            null);

        store.Add(SyncOperation.Record(operation.OpId, batch.Terminal.TerminalId, operation.Type, applied.Value.DocumentId, result.Status, JsonSerializer.Serialize(result, SyncJson.Options), operation.ClientCreatedAt, batch.Now, saleFlagged: operation.Type == SyncOperationTypes.SaleCompleted));
        foreach (var conflict in conflicts)
        {
            store.Add(conflict);
        }

        await store.SaveChangesAsync(cancellationToken);
        foreach (var conflict in conflicts)
        {
            await events.PublishAsync(
                new SyncConflictDetected(conflict.Id, operation.OpId, conflict.Kind, conflict.EntityType, conflict.EntityId, batch.Terminal.TerminalId),
                batch.Terminal.BranchId,
                cancellationToken);
        }

        return new ExecutionOutcome(ExecutionKind.Applied, result);
    }

    /// <summary>Records the result of a rejected operation in a transaction of its own, after the transaction of its attempt was rolled back.</summary>
    /// <param name="batch">The terminal and the instant of the batch.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="outcome">The rejected outcome.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the record is written.</returns>
    public async Task RecordRejectionAsync(BatchContext batch, ValidOperation operation, ExecutionOutcome outcome, CancellationToken cancellationToken)
    {
        if (await store.FindOperationAsync(operation.OpId, cancellationToken) is not null)
        {
            // Already recorded (or the op_id belongs to another terminal): the rejection must not overwrite it.
            return;
        }

        store.Add(SyncOperation.Record(operation.OpId, batch.Terminal.TerminalId, operation.Type, null, SyncOperationStatus.Rejected, JsonSerializer.Serialize(outcome.Result, SyncJson.Options), operation.ClientCreatedAt, batch.Now));
        await store.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The result of an operation that failed with an unexpected error.</summary>
    /// <param name="opId">The operation id.</param>
    /// <param name="detail">What went wrong.</param>
    /// <returns>A rejected outcome.</returns>
    public static ExecutionOutcome Failed(Guid opId, string detail) => Rejected(opId, ErrorCodes.OperationFailed, detail);

    private static ExecutionOutcome Rejected(Guid opId, string code, string? detail) =>
        new(ExecutionKind.Rejected, new OperationResult(opId, SyncOperationStatus.Rejected, null, null, null, new OperationError(code, detail)));

    private static string? DetailOf(Error error) =>
        error.Detail ?? (error.Errors is { Count: > 0 } fields ? string.Join("; ", fields.Select(field => $"{field.Field}: {field.Message}")) : null);

    private static ExecutionOutcome Replay(SyncOperation stored)
    {
        var original = JsonSerializer.Deserialize<OperationResult>(stored.Result, SyncJson.Options)
            ?? new OperationResult(stored.Id, stored.Status, stored.DocumentId, null, null, null);
        return new ExecutionOutcome(ExecutionKind.Duplicate, original with { Status = SyncOperationStatus.Duplicate });
    }

    private async Task<Result<Applied>> DispatchAsync(BatchContext batch, ValidOperation operation, CancellationToken cancellationToken) =>
        operation.Type switch
        {
            SyncOperationTypes.CustomerCreated => await ApplyCustomerAsync(batch, operation, cancellationToken),
            SyncOperationTypes.CashMovement => await ApplyCashMovementAsync(batch, operation, cancellationToken),
            SyncOperationTypes.SaleCompleted => await ApplySaleAsync(batch, operation, cancellationToken),
            _ => Error.From(ErrorCodes.UnknownOperation, detail: $"Unknown operation type '{operation.Type}'"),
        };

    private async Task<Result<Applied>> ApplyCustomerAsync(BatchContext batch, ValidOperation operation, CancellationToken cancellationToken)
    {
        var customer = Read<OfflineCustomer>(operation.Payload, "customer", out var problem);
        if (customer is null)
        {
            return Error.From(ErrorCodes.CustomerInvalid, detail: problem);
        }

        // An id that already leads to another customer cannot name a new one: the sales that carry it would keep going to the alias, not to it.
        if (await store.ResolveAliasAsync(SyncIdAlias.CustomerType, customer.Id, cancellationToken) is not null)
        {
            return Error.From(ErrorCodes.CustomerInvalid, detail: "The customer id is already in use");
        }

        var outcome = await customers.ApplyAsync(customer, batch.Terminal.TerminalId, cancellationToken);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        // The customer that holds the document may have been merged away (archived): the terminal is pointed at the one that survives.
        var customerId = outcome.Value.MergedWithExisting
            ? await store.ResolveAliasAsync(SyncIdAlias.CustomerType, outcome.Value.CustomerId, cancellationToken) ?? outcome.Value.CustomerId
            : outcome.Value.CustomerId;
        if (outcome.Value.MergedWithExisting && customerId != customer.Id)
        {
            store.Add(SyncIdAlias.Create(SyncIdAlias.CustomerType, customer.Id, customerId));
        }

        List<ConflictDraft> conflicts = outcome.Value.Conflict is { } conflict ? [new ConflictDraft(conflict.Kind, conflict.ClientVersion, conflict.ServerVersion)] : [];
        return new Applied(customerId, "customer", null, null, conflicts);
    }

    private async Task<Result<Applied>> ApplyCashMovementAsync(BatchContext batch, ValidOperation operation, CancellationToken cancellationToken)
    {
        var movement = Read<OfflineCashMovement>(operation.Payload, "movement", out var problem);
        if (movement is null)
        {
            return Error.From(ErrorCodes.ValidationFailed, detail: problem);
        }

        var outcome = await cash.ApplyMovementAsync(movement, batch.Terminal.RegisterId, batch.Terminal.TerminalId, cancellationToken);
        return outcome.IsFailure
            ? outcome.Error
            : new Applied(outcome.Value.DocumentId, "cash_movement", null, movement.UserId, []);
    }

    private async Task<Result<Applied>> ApplySaleAsync(BatchContext batch, ValidOperation operation, CancellationToken cancellationToken)
    {
        var sale = Read<OfflineSale>(operation.Payload, "sale", out var problem);
        if (sale is null)
        {
            return Error.From(ErrorCodes.SaleInvalid, detail: problem);
        }

        var conflicts = new List<ConflictDraft>();
        var customerId = await ResolveCustomerAsync(sale.CustomerId, cancellationToken);
        if (sale.CustomerId is { } asked && asked != CustomerIds.ConsumidorFinal && customerId is null)
        {
            conflicts.Add(new ConflictDraft(SyncConflictKinds.CustomerMissing, new { customer_id = asked, sale_id = sale.Id }, new { customer = (object?)null }));
        }

        var context = new OfflineSaleContext(batch.Terminal.TerminalId, batch.Terminal.RegisterId, batch.Terminal.BranchId, operation.ClientCreatedAt, batch.Terminal.ClockSkewMs);
        var outcome = await sales.ApplyAsync(sale with { CustomerId = customerId }, context, cancellationToken);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        conflicts.AddRange(outcome.Value.Conflicts.Select(conflict => new ConflictDraft(conflict.Kind, conflict.ClientVersion, conflict.ServerVersion)));
        return new Applied(outcome.Value.SaleId, "sale", outcome.Value.TicketNumber, sale.CashierId, conflicts);
    }

    /// <summary>The customer of a sale on the server: through the aliases of the customers created offline, and only if it exists (OFF-02 RN-10).</summary>
    private async Task<Guid?> ResolveCustomerAsync(Guid? clientId, CancellationToken cancellationToken)
    {
        if (clientId is not { } id || id == CustomerIds.ConsumidorFinal)
        {
            return null;
        }

        var serverId = await store.ResolveAliasAsync(SyncIdAlias.CustomerType, id, cancellationToken) ?? id;

        // The row lock is held until the operation commits: a merge of this customer waits for the sale, or has already archived it, and then the alias the
        // merge wrote in its transaction leads to the survivor.
        for (var hop = 0; hop < MaxMergeHops; hop++)
        {
            switch (await customerDirectory.LockForSaleAsync(serverId, cancellationToken))
            {
                case CustomerLockStatus.Active:
                    return serverId;
                case CustomerLockStatus.Archived:
                    var survivor = await store.ResolveAliasAsync(SyncIdAlias.CustomerType, serverId, cancellationToken);
                    if (survivor is not { } next || next == serverId)
                    {
                        return null;
                    }

                    serverId = next;
                    break;
                default:
                    return null;
            }
        }

        return null;
    }

    private static T? Read<T>(JsonElement payload, string property, out string? problem)
        where T : class
    {
        problem = null;
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.Object)
        {
            problem = $"The payload needs a '{property}' object";
            return null;
        }

        try
        {
            var value = element.Deserialize<T>(SyncJson.Options);
            problem = value is null ? $"The payload needs a '{property}' object" : null;
            return value;
        }
        catch (JsonException exception)
        {
            problem = $"The '{property}' object is malformed: {exception.Message}";
            return null;
        }
    }
}
