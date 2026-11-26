// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Infrastructure.Messaging;

/// <summary>Mediator: resolves the handler of a request and wraps it in the registered <see cref="IPipelineDecorator{TRequest,TResponse}"/> chain.</summary>
internal sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    private static readonly ConcurrentDictionary<(Type Request, Type Response, bool IsQuery), object> Invokers = new();

    public Task<Result<TResponse>> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default) =>
        Invoke<TResponse>(command, isQuery: false, cancellationToken);

    public async Task<Result> Send(ICommand command, CancellationToken cancellationToken = default)
    {
        var result = await Invoke<Unit>(command, isQuery: false, cancellationToken);
        return result.ToResult();
    }

    public Task<Result<TResponse>> Query<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default) =>
        Invoke<TResponse>(query, isQuery: true, cancellationToken);

    private Task<Result<TResponse>> Invoke<TResponse>(IBaseRequest request, bool isQuery, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var invoker = (RequestInvoker<TResponse>)Invokers.GetOrAdd(
            (request.GetType(), typeof(TResponse), isQuery),
            static key => Activator.CreateInstance(
                (key.IsQuery ? typeof(QueryInvoker<,>) : typeof(CommandInvoker<,>)).MakeGenericType(key.Request, key.Response))!);
        return invoker.Invoke(request, services, cancellationToken);
    }

    private abstract class RequestInvoker<TResponse>
    {
        public abstract Task<Result<TResponse>> Invoke(IBaseRequest request, IServiceProvider services, CancellationToken cancellationToken);

        protected static Task<Result<TResponse>> RunPipeline<TRequest>(
            TRequest request,
            IServiceProvider services,
            Func<Task<Result<TResponse>>> terminal,
            CancellationToken cancellationToken)
            where TRequest : IBaseRequest
        {
            RequestHandlerDelegate<TResponse> next = () => terminal();
            foreach (var decorator in services.GetServices<IPipelineDecorator<TRequest, TResponse>>().Reverse())
            {
                var inner = next;
                var current = decorator;
                next = () => current.Handle(request, inner, cancellationToken);
            }

            return next();
        }
    }

    private sealed class CommandInvoker<TRequest, TResponse> : RequestInvoker<TResponse>
        where TRequest : ICommand<TResponse>
    {
        public override Task<Result<TResponse>> Invoke(IBaseRequest request, IServiceProvider services, CancellationToken cancellationToken)
        {
            var typed = (TRequest)request;
            return RunPipeline(
                typed,
                services,
                () => services.GetRequiredService<ICommandHandler<TRequest, TResponse>>().Handle(typed, cancellationToken),
                cancellationToken);
        }
    }

    private sealed class QueryInvoker<TRequest, TResponse> : RequestInvoker<TResponse>
        where TRequest : IQuery<TResponse>
    {
        public override Task<Result<TResponse>> Invoke(IBaseRequest request, IServiceProvider services, CancellationToken cancellationToken)
        {
            var typed = (TRequest)request;
            return RunPipeline(
                typed,
                services,
                () => services.GetRequiredService<IQueryHandler<TRequest, TResponse>>().Handle(typed, cancellationToken),
                cancellationToken);
        }
    }
}
