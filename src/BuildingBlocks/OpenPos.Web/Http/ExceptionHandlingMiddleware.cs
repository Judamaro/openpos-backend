// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Http;

/// <summary>Turns exceptions into Problem Details. Unknown exceptions become <c>500 INTERNAL_ERROR</c> without leaking details.</summary>
/// <param name="next">The next middleware in the pipeline.</param>
/// <param name="mappers">Module-provided mappers from exceptions to errors.</param>
/// <param name="logger">The logger.</param>
internal sealed class ExceptionHandlingMiddleware(RequestDelegate next, IEnumerable<IExceptionMapper> mappers, ILogger<ExceptionHandlingMiddleware> logger)
{
    private readonly IExceptionMapper[] _mappers = mappers.ToArray();

    /// <summary>Runs the rest of the pipeline and renders any exception as Problem Details.</summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task that completes when the request has been handled.</returns>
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
