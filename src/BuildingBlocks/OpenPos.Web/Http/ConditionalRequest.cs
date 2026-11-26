// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Reflection;
using Microsoft.AspNetCore.Http;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Web.Http;

/// <summary><c>If-Match</c> / <c>ETag</c> helpers for optimistic concurrency (spec 0.1).</summary>
public static class ConditionalRequest
{
    public static string FormatETag(int version) => $"\"{version}\"";

    /// <summary>
    /// Reads the expected version from <c>If-Match</c>. A missing header is <c>428 PRECONDITION_REQUIRED</c>;
    /// a mismatching version is reported later by the command as <c>412 VERSION_MISMATCH</c>.
    /// </summary>
    public static Result<int> GetExpectedVersion(this HttpRequest request)
    {
        var header = request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(header))
        {
            return Error.From(ErrorCodes.PreconditionRequired, detail: "Send the current version of the resource in the If-Match header");
        }

        var token = header.Trim();
        if (token.StartsWith("W/", StringComparison.Ordinal))
        {
            token = token[2..];
        }

        token = token.Trim('"');
        return int.TryParse(token, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var version)
            ? version
            : Error.From(ErrorCodes.ValidationFailed, detail: "If-Match must carry the integer version of the resource");
    }
}

/// <summary>Minimal-API parameter that binds the <c>If-Match</c> header; throws a <see cref="DomainException"/> (rendered as 428/400) when missing or malformed.</summary>
public readonly record struct ExpectedVersion(int Value)
{
    public static ValueTask<ExpectedVersion> BindAsync(HttpContext context, ParameterInfo parameter)
    {
        var result = context.Request.GetExpectedVersion();
        return result.IsSuccess ? ValueTask.FromResult(new ExpectedVersion(result.Value)) : throw new DomainException(result.Error);
    }
}

/// <summary>Minimal-API parameter that binds the <c>Idempotency-Key</c> header. Absent is allowed (<see cref="Value"/> null); present must be a UUID.</summary>
public readonly record struct IdempotencyKey(string? Value)
{
    public const string HeaderName = "Idempotency-Key";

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

    public static ValueTask<IdempotencyKey> BindAsync(HttpContext context, ParameterInfo parameter)
    {
        var result = Read(context.Request);
        return result.IsSuccess ? ValueTask.FromResult(new IdempotencyKey(result.Value)) : throw new DomainException(result.Error);
    }
}
