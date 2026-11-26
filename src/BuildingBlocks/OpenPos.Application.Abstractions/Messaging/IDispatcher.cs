// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.Application.Abstractions.Messaging;

/// <summary>In-process mediator that runs every request through the decorator pipeline.</summary>
public interface IDispatcher
{
    Task<Result<TResponse>> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default);

    Task<Result> Send(ICommand command, CancellationToken cancellationToken = default);

    Task<Result<TResponse>> Query<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default);
}
