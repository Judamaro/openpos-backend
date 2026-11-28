// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Persistence;

/// <summary>Dapper helpers bound to the shared connection and transaction of an <see cref="IDbSession"/>.</summary>
public static class DbSessionExtensions
{
    /// <summary>Builds a Dapper command that enlists in the current transaction of the session.</summary>
    /// <param name="session">The session whose transaction the command joins.</param>
    /// <param name="sql">SQL text.</param>
    /// <param name="parameters">Anonymous object or dictionary with the SQL parameters.</param>
    /// <param name="cancellationToken">Token that cancels the command.</param>
    /// <returns>The command definition.</returns>
    public static CommandDefinition Command(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        new(sql, parameters, session.Transaction, cancellationToken: cancellationToken);

    /// <summary>Executes a statement and returns the number of affected rows.</summary>
    /// <param name="session">The session that provides the connection and transaction.</param>
    /// <param name="sql">SQL text.</param>
    /// <param name="parameters">Anonymous object or dictionary with the SQL parameters.</param>
    /// <param name="cancellationToken">Token that cancels the command.</param>
    /// <returns>The number of affected rows.</returns>
    public static Task<int> ExecuteAsync(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        session.Connection.ExecuteAsync(session.Command(sql, parameters, cancellationToken));

    /// <summary>Runs a query that must return at most one row.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="session">The session that provides the connection and transaction.</param>
    /// <param name="sql">SQL text.</param>
    /// <param name="parameters">Anonymous object or dictionary with the SQL parameters.</param>
    /// <param name="cancellationToken">Token that cancels the command.</param>
    /// <returns>The row, or the default value when there is none.</returns>
    public static Task<T?> QuerySingleOrDefaultAsync<T>(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        session.Connection.QuerySingleOrDefaultAsync<T>(session.Command(sql, parameters, cancellationToken));

    /// <summary>Runs a query and returns its first row.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="session">The session that provides the connection and transaction.</param>
    /// <param name="sql">SQL text.</param>
    /// <param name="parameters">Anonymous object or dictionary with the SQL parameters.</param>
    /// <param name="cancellationToken">Token that cancels the command.</param>
    /// <returns>The first row, or the default value when there is none.</returns>
    public static Task<T?> QueryFirstOrDefaultAsync<T>(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        session.Connection.QueryFirstOrDefaultAsync<T>(session.Command(sql, parameters, cancellationToken));

    /// <summary>Runs a query and returns every row.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="session">The session that provides the connection and transaction.</param>
    /// <param name="sql">SQL text.</param>
    /// <param name="parameters">Anonymous object or dictionary with the SQL parameters.</param>
    /// <param name="cancellationToken">Token that cancels the command.</param>
    /// <returns>The rows.</returns>
    public static Task<IEnumerable<T>> QueryAsync<T>(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        session.Connection.QueryAsync<T>(session.Command(sql, parameters, cancellationToken));

    /// <summary>Runs a query and returns the first column of its first row.</summary>
    /// <typeparam name="T">Scalar type.</typeparam>
    /// <param name="session">The session that provides the connection and transaction.</param>
    /// <param name="sql">SQL text.</param>
    /// <param name="parameters">Anonymous object or dictionary with the SQL parameters.</param>
    /// <param name="cancellationToken">Token that cancels the command.</param>
    /// <returns>The scalar value, or the default value when there is no row.</returns>
    public static Task<T?> ExecuteScalarAsync<T>(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        session.Connection.ExecuteScalarAsync<T>(session.Command(sql, parameters, cancellationToken));
}
