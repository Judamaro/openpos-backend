// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Http;

/// <summary>Minimal-API parameter that binds the <c>If-Match</c> header; throws a <see cref="DomainException"/> (rendered as 428/400) when missing or malformed.</summary>
/// <param name="Value">The expected resource version.</param>
public readonly record struct ExpectedVersion(int Value)
{
    /// <summary>Binds the parameter from the request headers (minimal-API <c>BindAsync</c> convention).</summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="parameter">The parameter being bound.</param>
    /// <returns>The bound expected version.</returns>
    /// <exception cref="DomainException">The <c>If-Match</c> header is missing or malformed.</exception>
    public static ValueTask<ExpectedVersion> BindAsync(HttpContext context, ParameterInfo parameter)
    {
        var result = context.Request.GetExpectedVersion();
        return result.IsSuccess ? ValueTask.FromResult(new ExpectedVersion(result.Value)) : throw new DomainException(result.Error);
    }
}
