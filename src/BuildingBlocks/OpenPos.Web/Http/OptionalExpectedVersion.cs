// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Http;

/// <summary>
/// Minimal-API parameter that binds an <c>If-Match</c> header the client may leave out (state-machine actions that are already guarded by the status
/// of the resource). A missing header gives a null <see cref="Value"/>; a malformed one throws a <see cref="DomainException"/> (rendered as 400).
/// </summary>
/// <param name="Value">The expected resource version, or null when the client sent no <c>If-Match</c>.</param>
public readonly record struct OptionalExpectedVersion(int? Value)
{
    /// <summary>Binds the parameter from the request headers (minimal-API <c>BindAsync</c> convention).</summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="parameter">The parameter being bound.</param>
    /// <returns>The bound expected version.</returns>
    /// <exception cref="DomainException">The <c>If-Match</c> header is present but malformed.</exception>
    public static ValueTask<OptionalExpectedVersion> BindAsync(HttpContext context, ParameterInfo parameter)
    {
        if (string.IsNullOrWhiteSpace(context.Request.Headers.IfMatch.ToString()))
        {
            return ValueTask.FromResult(new OptionalExpectedVersion(null));
        }

        var result = context.Request.GetExpectedVersion();
        return result.IsSuccess ? ValueTask.FromResult(new OptionalExpectedVersion(result.Value)) : throw new DomainException(result.Error);
    }
}
