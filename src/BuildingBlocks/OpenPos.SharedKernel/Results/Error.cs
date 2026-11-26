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
    IReadOnlyList<FieldError>? Errors = null)
{
    /// <summary>Creates an error from a catalog code; the type is taken from <see cref="ErrorCodes"/>.</summary>
    public static Error From(string code, string? message = null, string? detail = null, IReadOnlyList<FieldError>? errors = null) =>
        new(code, message ?? code, ErrorCodes.TypeOf(code), detail, errors);

    public static Error Validation(IReadOnlyList<FieldError> errors, string? detail = null) =>
        new(ErrorCodes.ValidationFailed, "Validation failed", ErrorCodes.TypeOf(ErrorCodes.ValidationFailed), detail, errors);

    public static Error Validation(string field, string message, string code = "invalid") =>
        Validation([new FieldError(field, code, message)]);

    public static Error NotFound(string? detail = null) => From(ErrorCodes.NotFound, detail: detail);

    public Error WithDetail(string? detail) => this with { Detail = detail };
}
