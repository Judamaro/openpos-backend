// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Infrastructure.Messaging;

/// <summary>Rejects commands carrying a payment card number in any free-text field (PAG-05 RN-2).</summary>
internal sealed class SensitiveDataDecorator<TRequest, TResponse> : IPipelineDecorator<TRequest, TResponse>
    where TRequest : IBaseRequest
{
    public Task<Result<TResponse>> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is ITransactionalCommand)
        {
            var path = SensitiveDataScanner.FindPan(request);
            if (path is not null)
            {
                return Task.FromResult<Result<TResponse>>(Error.From(
                    ErrorCodes.SensitiveDataRejected,
                    detail: "Payment card numbers must never be sent to this API",
                    errors: [new FieldError(path, "sensitive_data", "must not contain a card number")]));
            }
        }

        return next();
    }
}
