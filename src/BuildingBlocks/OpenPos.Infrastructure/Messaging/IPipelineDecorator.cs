// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Messaging;

/// <summary>A step of the dispatcher pipeline. Registration order defines the execution order (outermost first).</summary>
/// <typeparam name="TRequest">Request type handled by the pipeline.</typeparam>
/// <typeparam name="TResponse">Payload type of the request's result.</typeparam>
public interface IPipelineDecorator<in TRequest, TResponse>
    where TRequest : IBaseRequest
{
    /// <summary>Runs this step around the rest of the pipeline.</summary>
    /// <param name="request">The request being dispatched.</param>
    /// <param name="next">Continuation that runs the following steps and the handler.</param>
    /// <param name="cancellationToken">Token that cancels the request.</param>
    /// <returns>The result of the request, possibly short-circuited by this step.</returns>
    Task<Result<TResponse>> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
}
