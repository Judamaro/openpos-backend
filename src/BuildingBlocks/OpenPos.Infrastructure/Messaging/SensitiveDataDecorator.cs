// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Messaging;

/// <summary>Rejects commands carrying a payment card number in any free-text field (PAG-05 RN-2).</summary>
/// <typeparam name="TRequest">Request type handled by the pipeline.</typeparam>
/// <typeparam name="TResponse">Payload type of the request's result.</typeparam>
internal sealed class SensitiveDataDecorator<TRequest, TResponse> : IPipelineDecorator<TRequest, TResponse>
    where TRequest : IBaseRequest
{
    /// <inheritdoc />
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
