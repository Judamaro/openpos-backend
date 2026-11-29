// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Results;

/// <summary>Per-field detail of a validation error.</summary>
/// <param name="Field">Name of the offending field.</param>
/// <param name="Code">Machine-readable code of the field error.</param>
/// <param name="Message">Human-readable description of the field error.</param>
public sealed record FieldError(string Field, string Code, string Message);

/// <summary>A business or technical error with a stable <see cref="Code"/> (see <see cref="ErrorCodes"/>).</summary>
/// <param name="Code">Stable machine-readable error code.</param>
/// <param name="Message">Short human-readable title.</param>
/// <param name="Type">Category used by the web layer to choose the HTTP status.</param>
/// <param name="Detail">Optional occurrence-specific explanation.</param>
/// <param name="Errors">Optional per-field errors of a validation failure.</param>
/// <param name="Extensions">Optional extra members rendered in the Problem Details body.</param>
public sealed record Error(
    string Code,
    string Message,
    ErrorType Type,
    string? Detail = null,
    IReadOnlyList<FieldError>? Errors = null,
    IReadOnlyDictionary<string, object?>? Extensions = null)
{
    /// <summary>Extension key rendered as the <c>Retry-After</c> header (whole seconds) by the web layer.</summary>
    public const string RetryAfterSecondsKey = "retry_after_seconds";

    /// <summary>Creates an error from a catalog code; the type is taken from <see cref="ErrorCodes"/>.</summary>
    /// <param name="code">Catalog code.</param>
    /// <param name="message">Optional title; defaults to the code.</param>
    /// <param name="detail">Optional explanation.</param>
    /// <param name="errors">Optional field errors.</param>
    /// <returns>The error.</returns>
    public static Error From(string code, string? message = null, string? detail = null, IReadOnlyList<FieldError>? errors = null) =>
        new(code, message ?? code, ErrorCodes.TypeOf(code), detail, errors);

    /// <summary>Creates a <see cref="ErrorCodes.ValidationFailed"/> error from per-field errors.</summary>
    /// <param name="errors">Field errors.</param>
    /// <param name="detail">Optional explanation.</param>
    /// <returns>The validation error.</returns>
    public static Error Validation(IReadOnlyList<FieldError> errors, string? detail = null) =>
        new(ErrorCodes.ValidationFailed, "Validation failed", ErrorCodes.TypeOf(ErrorCodes.ValidationFailed), detail, errors);

    /// <summary>Creates a <see cref="ErrorCodes.ValidationFailed"/> error for a single field.</summary>
    /// <param name="field">Offending field.</param>
    /// <param name="message">Description of the problem.</param>
    /// <param name="code">Field error code.</param>
    /// <returns>The validation error.</returns>
    public static Error Validation(string field, string message, string code = "invalid") =>
        Validation([new FieldError(field, code, message)]);

    /// <summary>Creates a <see cref="ErrorCodes.NotFound"/> error.</summary>
    /// <param name="detail">Optional explanation, such as the missing resource.</param>
    /// <returns>The not-found error.</returns>
    public static Error NotFound(string? detail = null) => From(ErrorCodes.NotFound, detail: detail);

    /// <summary>Returns a copy with the given detail.</summary>
    /// <param name="detail">New detail.</param>
    /// <returns>The updated error.</returns>
    public Error WithDetail(string? detail) => this with { Detail = detail };

    /// <summary>Adds a member (snake_case key) to the Problem Details body, e.g. <c>locked_until</c>.</summary>
    /// <param name="key">Member name.</param>
    /// <param name="value">Member value.</param>
    /// <returns>A copy carrying the extension.</returns>
    public Error WithExtension(string key, object? value)
    {
        var extensions = Extensions is null ? new Dictionary<string, object?>() : new Dictionary<string, object?>(Extensions);
        extensions[key] = value;
        return this with { Extensions = extensions };
    }

    /// <summary>Adds the <see cref="RetryAfterSecondsKey"/> extension, rounded up to whole seconds (minimum one).</summary>
    /// <param name="delay">Time the client should wait.</param>
    /// <returns>A copy carrying the extension.</returns>
    public Error WithRetryAfter(TimeSpan delay) =>
        WithExtension(RetryAfterSecondsKey, (int)Math.Max(1, Math.Ceiling(delay.TotalSeconds)));
}
