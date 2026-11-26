// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;
using OpenPos.Web.Problems;

namespace OpenPos.Web.Http;

/// <summary>Turns exceptions into Problem Details. Unknown exceptions become <c>500 INTERNAL_ERROR</c> without leaking details.</summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, IEnumerable<IExceptionMapper> mappers, ILogger<ExceptionHandlingMiddleware> logger)
{
    private readonly IExceptionMapper[] _mappers = mappers.ToArray();

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client went away; nothing to write.
        }
        catch (Exception ex)
        {
            if (context.Response.HasStarted)
            {
                logger.LogError(ex, "Unhandled exception after the response started");
                throw;
            }

            var error = Map(ex);
            if (error.Type == ErrorType.Failure)
            {
                logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
            }
            else
            {
                logger.LogInformation("Request failed with {ErrorCode}: {Message}", error.Code, ex.Message);
            }

            context.Response.Clear();
            await ProblemResult.WriteAsync(context, error);
        }
    }

    private Error Map(Exception exception)
    {
        if (exception is DomainException domain)
        {
            return domain.Error;
        }

        foreach (var mapper in _mappers)
        {
            if (mapper.Map(exception) is { } mapped)
            {
                return mapped;
            }
        }

        return exception switch
        {
            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => Error.From(ErrorCodes.FileTooLarge),
            BadHttpRequestException bad => Error.From(ErrorCodes.ValidationFailed, detail: bad.Message),
            JsonException => Error.From(ErrorCodes.ValidationFailed, detail: "The request body is not valid JSON"),
            _ => Error.From(ErrorCodes.InternalError),
        };
    }
}
