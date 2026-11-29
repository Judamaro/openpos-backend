// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Messaging;

/// <summary>
/// Audits every request that ends in a 403 (permission denials and the limit/approval codes). It sits outside the transaction
/// decorator, so the denial is recorded after the command's transaction was rolled back, on its own short transaction.
/// Requests dispatched from inside another transaction are skipped: the outermost request records the denial.
/// </summary>
/// <typeparam name="TRequest">Request type handled by the pipeline.</typeparam>
/// <typeparam name="TResponse">Payload type of the request's result.</typeparam>
/// <param name="auditor">Records the denial.</param>
/// <param name="unitOfWork">Tells whether the request runs inside an outer transaction.</param>
internal sealed class PermissionDenialDecorator<TRequest, TResponse>(IPermissionDenialAuditor auditor, IUnitOfWork unitOfWork)
    : IPipelineDecorator<TRequest, TResponse>
    where TRequest : IBaseRequest
{
    /// <inheritdoc />
    public async Task<Result<TResponse>> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var result = await next();
        if (result.IsFailure && result.Error.Type == ErrorType.Forbidden && !unitOfWork.IsActive)
        {
            await auditor.RecordAsync(result.Error, cancellationToken: cancellationToken);
        }

        return result;
    }
}
