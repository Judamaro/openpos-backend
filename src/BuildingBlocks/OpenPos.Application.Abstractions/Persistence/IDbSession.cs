// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Persistence;

/// <summary>
/// One database connection (and, while a unit of work is active, one transaction) shared by every module
/// DbContext and by Dapper for the whole scope (spec §4.4).
/// </summary>
public interface IDbSession
{
    /// <summary>The open connection of this scope.</summary>
    DbConnection Connection { get; }

    /// <summary>The active transaction, or null when none is open.</summary>
    DbTransaction? Transaction { get; }
}

/// <summary>Handle returned by <see cref="IUnitOfWork.BeginAsync"/>. Disposing without committing rolls back.</summary>
public interface ITransactionScope : IAsyncDisposable
{
    /// <summary>False when the scope joined an already active transaction (commit and rollback are then owned by the outer scope).</summary>
    bool IsOwner { get; }

    /// <summary>Commits the transaction when this scope owns it.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the commit finished.</returns>
    Task CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>Rolls the transaction back when this scope owns it.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the rollback finished.</returns>
    Task RollbackAsync(CancellationToken cancellationToken = default);
}

/// <summary>Begins database transactions for command handling.</summary>
public interface IUnitOfWork
{
    /// <summary>Gets a value indicating whether a transaction is currently active.</summary>
    bool IsActive { get; }

    /// <summary>Begins a transaction, or joins the active one.</summary>
    /// <param name="isolationLevel">Isolation level of a new transaction.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The transaction scope.</returns>
    Task<ITransactionScope> BeginAsync(IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);
}
