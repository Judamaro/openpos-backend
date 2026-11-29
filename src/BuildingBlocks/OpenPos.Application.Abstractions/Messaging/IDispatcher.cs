// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Messaging;

/// <summary>In-process mediator that runs every request through the decorator pipeline.</summary>
public interface IDispatcher
{
    /// <summary>Sends a command that returns a response.</summary>
    /// <typeparam name="TResponse">Response type.</typeparam>
    /// <param name="command">Command to send.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The response, or a failure.</returns>
    Task<Result<TResponse>> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default);

    /// <summary>Sends a command without response.</summary>
    /// <param name="command">Command to send.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or a failure.</returns>
    Task<Result> Send(ICommand command, CancellationToken cancellationToken = default);

    /// <summary>Sends a read-only query.</summary>
    /// <typeparam name="TResponse">Response type.</typeparam>
    /// <param name="query">Query to run.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The response, or a failure.</returns>
    Task<Result<TResponse>> Query<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default);
}
