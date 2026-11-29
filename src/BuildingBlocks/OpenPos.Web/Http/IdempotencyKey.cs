// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Http;

/// <summary>Minimal-API parameter that binds the <c>Idempotency-Key</c> header. Absent is allowed (<see cref="Value"/> null); present must be a UUID.</summary>
/// <param name="Value">The normalized key (UUID, format <c>D</c>), or <see langword="null"/> when the header is absent.</param>
public readonly record struct IdempotencyKey(string? Value)
{
    /// <summary>Name of the header that carries the key.</summary>
    public const string HeaderName = "Idempotency-Key";

    /// <summary>Reads and validates the header.</summary>
    /// <param name="request">The incoming request.</param>
    /// <returns>The normalized key, <see langword="null"/> when absent, or a validation error when it is not a UUID.</returns>
    public static Result<string?> Read(HttpRequest request)
    {
        var raw = request.Headers[HeaderName].ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return Result<string?>.Success(null);
        }

        return Guid.TryParse(raw.Trim(), out var key)
            ? Result<string?>.Success(key.ToString("D"))
            : Error.From(ErrorCodes.ValidationFailed, detail: "Idempotency-Key must be a UUID");
    }

    /// <summary>Binds the parameter from the request headers (minimal-API <c>BindAsync</c> convention).</summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="parameter">The parameter being bound.</param>
    /// <returns>The bound key.</returns>
    /// <exception cref="DomainException">The header is present but not a UUID.</exception>
    public static ValueTask<IdempotencyKey> BindAsync(HttpContext context, ParameterInfo parameter)
    {
        var result = Read(context.Request);
        return result.IsSuccess ? ValueTask.FromResult(new IdempotencyKey(result.Value)) : throw new DomainException(result.Error);
    }
}
