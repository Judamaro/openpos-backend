// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Data;
using System.Data.Common;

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

    Task CommitAsync(CancellationToken cancellationToken = default);

    Task RollbackAsync(CancellationToken cancellationToken = default);
}

public interface IUnitOfWork
{
    bool IsActive { get; }

    Task<ITransactionScope> BeginAsync(IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default);
}
