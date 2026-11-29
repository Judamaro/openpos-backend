// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Messaging;

/// <summary>
/// Runs every FluentValidation validator of the request, checks that client-chosen identifiers are UUID v7 (D-06) and returns
/// <c>VALIDATION_FAILED</c> with per-field errors.
/// </summary>
/// <typeparam name="TRequest">Request type handled by the pipeline.</typeparam>
/// <typeparam name="TResponse">Payload type of the request's result.</typeparam>
/// <param name="validators">Validators registered for the request type.</param>
internal sealed class ValidationDecorator<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineDecorator<TRequest, TResponse>
    where TRequest : IBaseRequest
{
    /// <inheritdoc />
    public async Task<Result<TResponse>> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var validatorList = validators.ToList();
        var failures = new List<FieldError>(ClientIdValidator.Validate(request));
        if (validatorList.Count == 0)
        {
            return failures.Count == 0 ? await next() : Error.Validation(failures);
        }

        var context = new ValidationContext<TRequest>(request);
        foreach (var validator in validatorList)
        {
            var result = await validator.ValidateAsync(context, cancellationToken);
            failures.AddRange(result.Errors.Select(failure => new FieldError(
                NamingHelper.ToSnakeCasePath(failure.PropertyName),
                string.IsNullOrEmpty(failure.ErrorCode) ? "invalid" : NamingHelper.ToSnakeCase(failure.ErrorCode.Replace("Validator", string.Empty, StringComparison.Ordinal)),
                failure.ErrorMessage)));
        }

        return failures.Count == 0 ? await next() : Error.Validation(failures);
    }
}
