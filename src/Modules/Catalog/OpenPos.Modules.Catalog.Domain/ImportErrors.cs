// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Catalog of the expected errors of CSV imports (CAT-03; the codes are those of Annex C of the spec).</summary>
public static class ImportErrors
{
    /// <summary>The import job does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error JobNotFound() => Error.NotFound("Import job not found");

    /// <summary>The stored CSV of the job was removed.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error FileUnavailable() => Error.NotFound("The uploaded file is no longer available");

    /// <summary>The job produced no error report.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NoErrorReport() => Error.NotFound("The job has no error report");

    /// <summary>The job was already applied or is being applied.</summary>
    /// <returns>JOB_ALREADY_APPLIED.</returns>
    public static Error AlreadyApplied() => Error.From(ErrorCodes.JobAlreadyApplied);

    /// <summary>Only a validated job can be applied.</summary>
    /// <param name="status">The current status of the job.</param>
    /// <returns>JOB_NOT_VALIDATED.</returns>
    public static Error NotValidated(ImportJobStatus status) =>
        Error.From(ErrorCodes.JobNotValidated, detail: $"The job is {status.ToString().ToUpperInvariant()}");

    /// <summary>The file exceeds the size limit.</summary>
    /// <returns>FILE_TOO_LARGE.</returns>
    public static Error FileTooLarge() => Error.From(ErrorCodes.FileTooLarge, detail: "The file must not exceed 20 MB");

    /// <summary>The file has more rows than allowed.</summary>
    /// <param name="maxRows">The maximum number of rows.</param>
    /// <returns>FILE_TOO_LARGE.</returns>
    public static Error TooManyRows(int maxRows) => Error.From(ErrorCodes.FileTooLarge, detail: $"The file must not exceed {maxRows} rows");

    /// <summary>The file is not UTF-8 encoded.</summary>
    /// <returns>INVALID_ENCODING.</returns>
    public static Error InvalidEncoding() => Error.From(ErrorCodes.InvalidEncoding, detail: "The file must be UTF-8 encoded");

    /// <summary>The file is empty, so it has no header row.</summary>
    /// <returns>MISSING_HEADER.</returns>
    public static Error EmptyFile() => Error.From(ErrorCodes.MissingHeader, detail: "The file is empty; the first row must be the header");

    /// <summary>The first row is not a header with the <c>sku</c> column.</summary>
    /// <returns>MISSING_HEADER.</returns>
    public static Error MissingSkuHeader() => Error.From(ErrorCodes.MissingHeader, detail: "The first row must be a header containing at least the sku column");

    /// <summary>The upload is not a multipart form.</summary>
    /// <returns>VALIDATION_FAILED on <c>file</c>.</returns>
    public static Error NotMultipart() => Error.Validation("file", "send the CSV as multipart/form-data in the 'file' field");

    /// <summary>The multipart form has no <c>file</c> field.</summary>
    /// <returns>VALIDATION_FAILED on <c>file</c>.</returns>
    public static Error FileFieldRequired() => Error.Validation("file", "the 'file' field is required");

    /// <summary>The import mode is not one of the supported ones.</summary>
    /// <returns>VALIDATION_FAILED on <c>mode</c>.</returns>
    public static Error InvalidMode() => Error.Validation("mode", "must be CREATE_ONLY, UPDATE_ONLY or UPSERT");

    /// <summary>The CSV delimiter is neither a comma nor a semicolon.</summary>
    /// <returns>VALIDATION_FAILED on <c>delimiter</c>.</returns>
    public static Error InvalidDelimiter() => Error.Validation("delimiter", "must be , or ;");
}
