// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Http;

/// <summary><c>If-Match</c> / <c>ETag</c> helpers for optimistic concurrency (spec 0.1).</summary>
internal static class ConditionalRequest
{
    /// <summary>Formats a resource version as a strong ETag.</summary>
    /// <param name="version">The resource version.</param>
    /// <returns>The quoted ETag value.</returns>
    public static string FormatETag(int version) => $"\"{version}\"";

    /// <summary>
    /// Reads the expected version from <c>If-Match</c>. A missing header is <c>428 PRECONDITION_REQUIRED</c>;
    /// a mismatching version is reported later by the command as <c>412 VERSION_MISMATCH</c>.
    /// </summary>
    /// <param name="request">The incoming request.</param>
    /// <returns>The expected version, or a validation / precondition error.</returns>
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
