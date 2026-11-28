// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Messaging;

/// <summary>Root marker of everything the <see cref="IDispatcher"/> can send.</summary>
public interface IBaseRequest;

/// <summary>Marker: the command runs inside a database transaction (default for every command).</summary>
public interface ITransactionalCommand;

/// <summary>Marker: opts a command out of the transaction decorator.</summary>
public interface INonTransactionalCommand;

/// <summary>A state-changing request that returns <typeparamref name="TResponse"/> on success.</summary>
/// <typeparam name="TResponse">Response type.</typeparam>
public interface ICommand<TResponse> : IBaseRequest, ITransactionalCommand;

/// <summary>A state-changing request without a response body.</summary>
public interface ICommand : ICommand<OpenPos.SharedKernel.Results.Unit>;

/// <summary>A read-only request.</summary>
/// <typeparam name="TResponse">Response type.</typeparam>
public interface IQuery<TResponse> : IBaseRequest;

/// <summary>Commands carrying the client <c>Idempotency-Key</c>; the idempotency decorator replays the stored response.</summary>
public interface IIdempotentCommand
{
    /// <summary>Gets the client <c>Idempotency-Key</c>, or null when none was sent.</summary>
    string? IdempotencyKey { get; }
}

/// <summary>Request whose required permission depends on its data and is therefore evaluated by the handler.</summary>
public interface IRequirePermission
{
    /// <summary>Gets the permission code required by this request.</summary>
    string Permission { get; }
}
