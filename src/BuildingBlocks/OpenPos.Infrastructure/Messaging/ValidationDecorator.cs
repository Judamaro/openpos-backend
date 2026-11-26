// SPDX-License-Identifier: AGPL-3.0-or-later
using FluentValidation;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Infrastructure.Json;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Infrastructure.Messaging;

/// <summary>Runs every FluentValidation validator of the request and returns <c>VALIDATION_FAILED</c> with per-field errors.</summary>
internal sealed class ValidationDecorator<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineDecorator<TRequest, TResponse>
    where TRequest : IBaseRequest
{
    public async Task<Result<TResponse>> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var validatorList = validators.ToList();
        if (validatorList.Count == 0)
        {
            return await next();
        }

        var context = new ValidationContext<TRequest>(request);
        var failures = new List<FieldError>();
        foreach (var validator in validatorList)
        {
            var result = await validator.ValidateAsync(context, cancellationToken);
            failures.AddRange(result.Errors.Select(f => new FieldError(
                NamingHelper.ToSnakeCasePath(f.PropertyName),
                string.IsNullOrEmpty(f.ErrorCode) ? "invalid" : NamingHelper.ToSnakeCase(f.ErrorCode.Replace("Validator", string.Empty, StringComparison.Ordinal)),
                f.ErrorMessage)));
        }

        return failures.Count == 0 ? await next() : Error.Validation(failures);
    }
}
