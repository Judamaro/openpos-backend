// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Catalog of the expected errors of the initial-stock import (the codes are those of Annex C of the spec).</summary>
public static class StockImportErrors
{
    /// <summary>The file has a header but no data rows.</summary>
    /// <returns>VALIDATION_FAILED on <c>rows</c>.</returns>
    public static Error NoRows() => Error.Validation("rows", "the file has no data rows", "required");

    /// <summary>The file has more rows than a synchronous import accepts.</summary>
    /// <param name="maxRows">The maximum number of rows.</param>
    /// <returns>LINE_LIMIT_EXCEEDED.</returns>
    public static Error TooManyRows(int maxRows) => Error.From(ErrorCodes.LineLimitExceeded, detail: $"at most {maxRows} rows are accepted");

    /// <summary>The rows were checked and at least one is invalid, so nothing was imported.</summary>
    /// <param name="code">The code that summarizes the failures.</param>
    /// <param name="errors">The per-row errors.</param>
    /// <returns>An error with the given code and the row errors.</returns>
    public static Error Rejected(string code, IReadOnlyList<FieldError> errors) =>
        Error.From(code, detail: $"{errors.Count} row(s) were rejected; nothing was imported", errors: errors);

    /// <summary>The file is not valid UTF-8.</summary>
    /// <returns>INVALID_ENCODING.</returns>
    public static Error InvalidEncoding() => Error.From(ErrorCodes.InvalidEncoding, detail: "The file must be UTF-8");

    /// <summary>The file has no header row.</summary>
    /// <returns>MISSING_HEADER.</returns>
    public static Error HeaderMissing() => Error.From(ErrorCodes.MissingHeader, detail: "The file has no header row (sku,quantity,unit_cost)");

    /// <summary>The header lacks the sku or quantity column.</summary>
    /// <returns>MISSING_HEADER.</returns>
    public static Error HeaderIncomplete() =>
        Error.From(ErrorCodes.MissingHeader, detail: "The header must contain at least sku and quantity (unit_cost is optional)");

    /// <summary>Some rows could not be read (not a number, missing SKU).</summary>
    /// <param name="errors">The per-row errors.</param>
    /// <returns>VALIDATION_FAILED with the row errors.</returns>
    public static Error UnreadableRows(IReadOnlyList<FieldError> errors) =>
        Error.From(ErrorCodes.ValidationFailed, detail: $"{errors.Count} row(s) could not be read; nothing was imported", errors: errors);

    /// <summary>The upload exceeds the size limit.</summary>
    /// <returns>FILE_TOO_LARGE.</returns>
    public static Error FileTooLarge() => Error.From(ErrorCodes.FileTooLarge, detail: "The file must not exceed 5 MB");

    /// <summary>The request is not multipart/form-data.</summary>
    /// <returns>VALIDATION_FAILED on <c>file</c>.</returns>
    public static Error NotMultipart() => Error.Validation("file", "send the CSV as multipart/form-data in the 'file' field");

    /// <summary>The multipart body has no <c>file</c> field.</summary>
    /// <returns>VALIDATION_FAILED on <c>file</c>.</returns>
    public static Error FileRequired() => Error.Validation("file", "the 'file' field is required");
}
