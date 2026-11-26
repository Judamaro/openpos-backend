// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Infrastructure.Messaging;

/// <summary>Logs request name, duration and outcome. Request contents are never logged (PAN safety).</summary>
internal sealed class LoggingDecorator<TRequest, TResponse>(ILogger<LoggingDecorator<TRequest, TResponse>> logger)
    : IPipelineDecorator<TRequest, TResponse>
    where TRequest : IBaseRequest
{
    public async Task<Result<TResponse>> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var name = typeof(TRequest).Name;
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await next();
            var elapsed = Stopwatch.GetElapsedTime(started);
            if (result.IsSuccess)
            {
                logger.LogDebug("Handled {Request} in {ElapsedMs} ms", name, elapsed.TotalMilliseconds);
            }
            else
            {
                logger.LogInformation("Request {Request} failed with {ErrorCode} in {ElapsedMs} ms", name, result.Error.Code, elapsed.TotalMilliseconds);
            }

            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Request {Request} threw after {ElapsedMs} ms", name, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }
    }
}
