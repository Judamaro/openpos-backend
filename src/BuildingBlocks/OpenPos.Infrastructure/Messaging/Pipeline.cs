// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Infrastructure.Messaging;

public delegate Task<Result<TResponse>> RequestHandlerDelegate<TResponse>();

/// <summary>A step of the dispatcher pipeline. Registration order defines the execution order (outermost first).</summary>
public interface IPipelineDecorator<in TRequest, TResponse>
    where TRequest : IBaseRequest
{
    Task<Result<TResponse>> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
}
