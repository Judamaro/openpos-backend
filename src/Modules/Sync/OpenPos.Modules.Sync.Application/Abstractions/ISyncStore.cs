// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Abstractions;

/// <summary>Persistence of the records of the sync (operations, aliases, conflicts).</summary>
internal interface ISyncStore
{
    /// <summary>Finds a processed operation.</summary>
    /// <param name="opId">The operation id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The record, or null.</returns>
    Task<SyncOperation?> FindOperationAsync(Guid opId, CancellationToken cancellationToken);

    /// <summary>Resolves the id a terminal generated to the one the server holds, following the chain of aliases to the final one (at most 8 hops, so a cycle cannot loop).</summary>
    /// <param name="entityType">The type of entity.</param>
    /// <param name="clientId">The id the terminal generated.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The server id, or null when there is no alias.</returns>
    Task<Guid?> ResolveAliasAsync(string entityType, Guid clientId, CancellationToken cancellationToken);

    /// <summary>Points every alias that resolves to <paramref name="fromServerId"/> at <paramref name="toServerId"/>, in the current transaction (a merged customer's aliases follow the survivor).</summary>
    /// <param name="entityType">The type of entity.</param>
    /// <param name="fromServerId">The server id that stops being the final one.</param>
    /// <param name="toServerId">The server id that stays.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the aliases are updated.</returns>
    Task RepointAliasesAsync(string entityType, Guid fromServerId, Guid toServerId, CancellationToken cancellationToken);

    /// <summary>
    /// Points the alias whose client id is <paramref name="clientId"/> at <paramref name="serverId"/>, in the current transaction, when it points elsewhere (a merged
    /// customer's own alias must follow the merge, or a later push with that id would reach the wrong customer). Does nothing when there is no such alias.
    /// </summary>
    /// <param name="entityType">The type of entity.</param>
    /// <param name="clientId">The client id of the alias.</param>
    /// <param name="serverId">The server id it must point at.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the alias is updated.</returns>
    Task PointAliasAsync(string entityType, Guid clientId, Guid serverId, CancellationToken cancellationToken);

    /// <summary>Adds an operation record.</summary>
    /// <param name="operation">The record.</param>
    void Add(SyncOperation operation);

    /// <summary>Adds an alias.</summary>
    /// <param name="alias">The alias.</param>
    void Add(SyncIdAlias alias);

    /// <summary>Adds a conflict.</summary>
    /// <param name="conflict">The conflict.</param>
    void Add(SyncConflict conflict);

    /// <summary>Loads a conflict for update.</summary>
    /// <param name="id">The conflict.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The tracked conflict, or null.</returns>
    Task<SyncConflict?> FindConflictAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Makes the next write check the version the client saw.</summary>
    /// <param name="conflict">The tracked conflict.</param>
    /// <param name="expectedVersion">The version the client saw.</param>
    void SetExpectedVersion(SyncConflict conflict, int expectedVersion);

    /// <summary>Writes the pending records.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when they are written.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>The per-terminal advisory lock that serializes the batches of one terminal (OFF-02 RN-3).</summary>
internal interface IBatchLock
{
    /// <summary>Waits, for a bounded time, for the lock of a terminal and holds it until the result is disposed.</summary>
    /// <param name="terminalId">The terminal.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The held lock, or null when another push kept it for the whole wait.</returns>
    Task<IAsyncDisposable?> AcquireAsync(Guid terminalId, CancellationToken cancellationToken);
}

/// <summary>Runs one operation in a transaction of its own, so that a failure only rolls back that operation (OFF-02 RN-3).</summary>
internal interface ISyncOperationExecutor
{
    /// <summary>Applies the operation, commits it, or records its rejection.</summary>
    /// <param name="batch">The terminal and the instant of the batch.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>What happened to it.</returns>
    Task<ExecutionOutcome> ExecuteAsync(BatchContext batch, ValidOperation operation, CancellationToken cancellationToken);
}

/// <summary>An operation of the batch that passed the validation of its envelope.</summary>
/// <param name="OpId">The operation id.</param>
/// <param name="Type">The kind of operation.</param>
/// <param name="ClientCreatedAt">When the terminal created it.</param>
/// <param name="Payload">The document.</param>
internal sealed record ValidOperation(Guid OpId, string Type, DateTimeOffset ClientCreatedAt, JsonElement Payload);

/// <summary>
/// The commit-safe watermark of the pull: rows stamped before it are final. A row is stamped inside the transaction that writes it, at or after the start of
/// that transaction, so no transaction still in flight can commit a row stamped before the oldest of them.
/// </summary>
internal interface IPullWatermark
{
    /// <summary>
    /// The exclusive upper bound of the change instants a pull may serve: the earlier of the instant of the call and the start of the oldest transaction that holds a
    /// transaction id (a writer in flight), minus the safety lag <c>Sync:PullSafetyLagSeconds</c> (the margin for the clock skew between the application, which
    /// stamps the rows, and the database, which dates the transactions).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The watermark.</returns>
    Task<DateTimeOffset> GetAsync(CancellationToken cancellationToken);
}
