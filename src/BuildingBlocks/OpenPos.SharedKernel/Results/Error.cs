// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Results;

/// <summary>Per-field detail of a validation error.</summary>
public sealed record FieldError(string Field, string Code, string Message);

/// <summary>A business or technical error with a stable <see cref="Code"/> (see <see cref="ErrorCodes"/>).</summary>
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
    public static Error From(string code, string? message = null, string? detail = null, IReadOnlyList<FieldError>? errors = null) =>
        new(code, message ?? code, ErrorCodes.TypeOf(code), detail, errors);

    public static Error Validation(IReadOnlyList<FieldError> errors, string? detail = null) =>
        new(ErrorCodes.ValidationFailed, "Validation failed", ErrorCodes.TypeOf(ErrorCodes.ValidationFailed), detail, errors);

    public static Error Validation(string field, string message, string code = "invalid") =>
        Validation([new FieldError(field, code, message)]);

    public static Error NotFound(string? detail = null) => From(ErrorCodes.NotFound, detail: detail);

    public Error WithDetail(string? detail) => this with { Detail = detail };

    /// <summary>Adds a member (snake_case key) to the Problem Details body, e.g. <c>locked_until</c>.</summary>
    public Error WithExtension(string key, object? value)
    {
        var extensions = Extensions is null ? new Dictionary<string, object?>() : new Dictionary<string, object?>(Extensions);
        extensions[key] = value;
        return this with { Extensions = extensions };
    }

    public Error WithRetryAfter(TimeSpan delay) =>
        WithExtension(RetryAfterSecondsKey, (int)Math.Max(1, Math.Ceiling(delay.TotalSeconds)));
}
