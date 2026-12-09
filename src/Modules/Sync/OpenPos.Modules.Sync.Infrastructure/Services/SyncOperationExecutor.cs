// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Services;

/// <summary>
/// <see cref="ISyncOperationExecutor"/>: every operation runs in a DI scope of its own, with its own connection, transaction and change trackers, so a
/// failed operation rolls back only itself and leaves nothing half-tracked for the next one (OFF-02 RN-3). A rejected operation is rolled back and its result is recorded
/// afterwards in a small transaction of its own (if that cannot be written either, the operation is answered as an unexpected failure so the terminal sends it again); one that failed unexpectedly is rolled back and not recorded, so a retry applies it.
/// </summary>
/// <param name="scopes">Creates the scope of an operation.</param>
/// <param name="logger">The logger.</param>
internal sealed class SyncOperationExecutor(IServiceScopeFactory scopes, ILogger<SyncOperationExecutor> logger) : ISyncOperationExecutor
{
    /// <inheritdoc />
    public async Task<ExecutionOutcome> ExecuteAsync(BatchContext batch, ValidOperation operation, CancellationToken cancellationToken)
    {
        ExecutionOutcome outcome;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await using var transaction = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken: cancellationToken);
            outcome = await scope.ServiceProvider.GetRequiredService<OperationProcessor>().ApplyAsync(batch, operation, cancellationToken);
            if (outcome.Kind == ExecutionKind.Applied)
            {
                await transaction.CommitAsync(cancellationToken);
            }
            else
            {
                await transaction.RollbackAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The sync operation {OpId} of type {Type} failed unexpectedly", operation.OpId, operation.Type);
            outcome = OperationProcessor.Failed(operation.OpId, "The operation could not be applied because of an internal error");
        }

        // An unexpected failure (a deadlock, a lost connection) says nothing about the document: it is answered but not remembered, so the terminal can send it again.
        if (outcome.Kind == ExecutionKind.Rejected && outcome.Result.Error?.Code is not (ErrorCodes.OperationFailed or ErrorCodes.OpIdConflict)
            && !await RecordRejectionAsync(batch, operation, outcome, cancellationToken))
        {
            // The definitive answer could not be remembered, so it is not given: the terminal sends the operation again.
            return OperationProcessor.Failed(operation.OpId, "The operation could not be applied because of an internal error");
        }

        return outcome;
    }

    private async Task<bool> RecordRejectionAsync(BatchContext batch, ValidOperation operation, ExecutionOutcome outcome, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await using var transaction = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken: cancellationToken);
            await scope.ServiceProvider.GetRequiredService<OperationProcessor>().RecordRejectionAsync(batch, operation, outcome, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The rejection of the sync operation {OpId} could not be recorded", operation.OpId);
            return false;
        }
    }
}
