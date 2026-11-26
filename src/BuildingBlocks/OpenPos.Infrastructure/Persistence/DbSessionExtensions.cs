// SPDX-License-Identifier: AGPL-3.0-or-later
using Dapper;
using OpenPos.Application.Abstractions.Persistence;

namespace OpenPos.Infrastructure.Persistence;

/// <summary>Dapper helpers bound to the shared connection and transaction of an <see cref="IDbSession"/>.</summary>
public static class DbSessionExtensions
{
    public static CommandDefinition Command(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        new(sql, parameters, session.Transaction, cancellationToken: cancellationToken);

    public static Task<int> ExecuteAsync(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        session.Connection.ExecuteAsync(session.Command(sql, parameters, cancellationToken));

    public static Task<T?> QuerySingleOrDefaultAsync<T>(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        session.Connection.QuerySingleOrDefaultAsync<T>(session.Command(sql, parameters, cancellationToken));

    public static Task<T?> QueryFirstOrDefaultAsync<T>(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        session.Connection.QueryFirstOrDefaultAsync<T>(session.Command(sql, parameters, cancellationToken));

    public static Task<IEnumerable<T>> QueryAsync<T>(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        session.Connection.QueryAsync<T>(session.Command(sql, parameters, cancellationToken));

    public static Task<T?> ExecuteScalarAsync<T>(this IDbSession session, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        session.Connection.ExecuteScalarAsync<T>(session.Command(sql, parameters, cancellationToken));
}
