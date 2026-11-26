// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Messaging;

/// <summary>Root marker of everything the <see cref="IDispatcher"/> can send.</summary>
public interface IBaseRequest;

/// <summary>Marker: the command runs inside a database transaction (default for every command).</summary>
public interface ITransactionalCommand;

/// <summary>Marker: opts a command out of the transaction decorator.</summary>
public interface INonTransactionalCommand;

/// <summary>A state-changing request that returns <typeparamref name="TResponse"/> on success.</summary>
public interface ICommand<TResponse> : IBaseRequest, ITransactionalCommand;

/// <summary>A state-changing request without a response body.</summary>
public interface ICommand : ICommand<OpenPos.SharedKernel.Results.Unit>;

/// <summary>A read-only request.</summary>
public interface IQuery<TResponse> : IBaseRequest;

/// <summary>Commands carrying the client <c>Idempotency-Key</c>; the idempotency decorator replays the stored response.</summary>
public interface IIdempotentCommand
{
    string? IdempotencyKey { get; }
}

/// <summary>Request whose required permission depends on its data and is therefore evaluated by the handler.</summary>
public interface IRequirePermission
{
    string Permission { get; }
}
