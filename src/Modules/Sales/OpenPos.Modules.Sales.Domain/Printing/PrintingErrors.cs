// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Printing;

/// <summary>Errors of printers and print templates (TIC-01).</summary>
public static class PrintingErrors
{
    /// <summary>PRINTER_NOT_FOUND (404).</summary>
    /// <returns>The error.</returns>
    public static Error PrinterNotFound() => Error.From(ErrorCodes.PrinterNotFound, detail: "The printer does not exist");

    /// <summary>NOT_FOUND: the template does not exist.</summary>
    /// <returns>The error.</returns>
    public static Error TemplateNotFound() => Error.NotFound("Print template not found");

    /// <summary>TEMPLATE_INVALID (422): the template body is not valid logic-less Mustache; carries the position of the problem.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="line">1-based line.</param>
    /// <param name="column">1-based column.</param>
    /// <returns>The error.</returns>
    public static Error TemplateInvalid(string message, int line, int column) =>
        Error.From(
            ErrorCodes.TemplateInvalid,
            detail: $"{message} (line {line}, column {column})",
            errors: [new FieldError("body", "template_invalid", $"{message} (line {line}, column {column})")])
            .WithExtension("line", line)
            .WithExtension("column", column);

    /// <summary>VALIDATION_FAILED for a field of a printer or template.</summary>
    /// <param name="field">The field.</param>
    /// <param name="message">What is wrong.</param>
    /// <returns>The error.</returns>
    public static Error Invalid(string field, string message) => Error.Validation(field, message, "invalid");
}
