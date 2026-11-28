// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Messaging;

/// <summary>
/// Opens a <c>ReadCommitted</c> transaction around every command, commits on success and rolls back on a failed
/// <see cref="Result"/> or an exception. Outbox events and audit entries written by the handler travel inside it.
/// </summary>
/// <typeparam name="TRequest">Request type handled by the pipeline.</typeparam>
/// <typeparam name="TResponse">Payload type of the request's result.</typeparam>
/// <param name="unitOfWork">Opens and ends the transaction.</param>
internal sealed class TransactionDecorator<TRequest, TResponse>(IUnitOfWork unitOfWork) : IPipelineDecorator<TRequest, TResponse>
    where TRequest : IBaseRequest
{
    /// <inheritdoc />
    public async Task<Result<TResponse>> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is not ITransactionalCommand || request is INonTransactionalCommand)
        {
            return await next();
        }

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var result = await next();
        if (scope.IsOwner)
        {
            if (result.IsSuccess)
            {
                await scope.CommitAsync(cancellationToken);
            }
            else
            {
                await scope.RollbackAsync(cancellationToken);
            }
        }

        return result;
    }
}
