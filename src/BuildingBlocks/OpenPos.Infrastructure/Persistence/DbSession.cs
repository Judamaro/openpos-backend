// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Persistence;

/// <summary>
/// Scoped holder of the single <see cref="NpgsqlConnection"/> and <see cref="NpgsqlTransaction"/> used by every
/// module DbContext and by Dapper during a request, command or job (spec §4.4).
/// </summary>
/// <param name="dataSource">Source of the connection, opened lazily on first use.</param>
internal sealed class DbSession(NpgsqlDataSource dataSource) : IDbSession, IUnitOfWork, IAsyncDisposable, IDisposable
{
    private DbConnection? _connection;
    private DbTransaction? _transaction;
    private bool _adopted;

    /// <inheritdoc />
    public DbConnection Connection => _connection ??= dataSource.OpenConnection();

    /// <inheritdoc />
    public DbTransaction? Transaction => _transaction;

    /// <inheritdoc />
    public bool IsActive => _transaction is not null;

    /// <inheritdoc />
    public async Task<ITransactionScope> BeginAsync(IsolationLevel isolationLevel = IsolationLevel.ReadCommitted, CancellationToken cancellationToken = default)
    {
        if (_transaction is not null)
        {
            return JoinedScope.Instance;
        }

        _connection ??= await dataSource.OpenConnectionAsync(cancellationToken);
        _transaction = await _connection.BeginTransactionAsync(isolationLevel, cancellationToken);
        return new OwnedScope(this, _transaction);
    }

    /// <inheritdoc />
    public void Adopt(DbConnection connection, DbTransaction transaction)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        if (_connection is not null || _transaction is not null)
        {
            throw new InvalidOperationException("The session already has a connection; adopt before using it.");
        }

        _connection = connection;
        _transaction = transaction;
        _adopted = true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_adopted)
        {
            Release();
            return;
        }

        _transaction?.Dispose();
        _transaction = null;
        _connection?.Dispose();
        _connection = null;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_adopted)
        {
            Release();
            return;
        }

        if (_transaction is not null)
        {
            await _transaction.DisposeAsync();
            _transaction = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }

    private void Release()
    {
        _transaction = null;
        _connection = null;
        _adopted = false;
    }

    private async Task EndAsync(DbTransaction transaction, bool commit, CancellationToken cancellationToken)
    {
        if (!ReferenceEquals(_transaction, transaction))
        {
            return;
        }

        try
        {
            if (commit)
            {
                await transaction.CommitAsync(cancellationToken);
            }
            else
            {
                await transaction.RollbackAsync(cancellationToken);
            }
        }
        finally
        {
            await transaction.DisposeAsync();
            _transaction = null;
        }
    }

    private sealed class JoinedScope : ITransactionScope
    {
        public static readonly JoinedScope Instance = new();

        public bool IsOwner => false;

        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RollbackAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The outer transaction owner decides the rollback; return a failed Result or throw.");

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class OwnedScope(DbSession session, DbTransaction transaction) : ITransactionScope
    {
        private bool _completed;

        public bool IsOwner => true;

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            _completed = true;
            await session.EndAsync(transaction, commit: true, cancellationToken);
        }

        public async Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            _completed = true;
            await session.EndAsync(transaction, commit: false, cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            if (!_completed)
            {
                _completed = true;
                await session.EndAsync(transaction, commit: false, CancellationToken.None);
            }
        }
    }
}
