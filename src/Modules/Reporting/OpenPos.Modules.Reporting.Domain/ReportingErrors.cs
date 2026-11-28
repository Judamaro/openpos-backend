// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>Catalog of the errors of the Reporting module (codes of Annex C).</summary>
public static class ReportingErrors
{
    /// <summary>More than two dimensions were requested.</summary>
    /// <returns>The <c>TOO_MANY_DIMENSIONS</c> error.</returns>
    public static Error TooManyDimensions() => Error.From(ErrorCodes.TooManyDimensions, detail: "At most 2 dimensions can be combined");

    /// <summary>A dimension name is not valid for the report.</summary>
    /// <param name="name">The offending name.</param>
    /// <returns>A validation error on <c>group_by</c>.</returns>
    public static Error InvalidDimension(string name) => Error.Validation("group_by", $"'{name}' is not a dimension of this report", "invalid");

    /// <summary>A metric name is not valid for the report.</summary>
    /// <param name="name">The offending name.</param>
    /// <returns>The <c>INVALID_METRIC</c> error.</returns>
    public static Error InvalidMetric(string name) => Error.From(ErrorCodes.InvalidMetric, detail: $"'{name}' is not a metric of this report");

    /// <summary>The range is longer than 366 days.</summary>
    /// <returns>The <c>DATE_RANGE_TOO_LARGE</c> error.</returns>
    public static Error DateRangeTooLarge() => Error.From(ErrorCodes.DateRangeTooLarge, detail: "The range cannot exceed 366 days");

    /// <summary><c>from</c> is after <c>to</c>.</summary>
    /// <returns>A validation error on <c>from</c>.</returns>
    public static Error InvalidRange() => Error.Validation("from", "must not be after 'to'", "invalid_range");

    /// <summary>The <c>basis</c> value is unknown.</summary>
    /// <returns>A validation error on <c>basis</c>.</returns>
    public static Error InvalidBasis() => Error.Validation("basis", "must be sale_date or accounting_date", "invalid");

    /// <summary>The <c>period</c> value of the dashboard is unknown.</summary>
    /// <returns>A validation error on <c>period</c>.</returns>
    public static Error InvalidPeriod() => Error.Validation("period", "must be today, 7d, 30d or mtd", "invalid");

    /// <summary>The caller has no role assignment that grants the permission in the requested branch.</summary>
    /// <param name="permission">The permission.</param>
    /// <returns>A <c>FORBIDDEN</c> error.</returns>
    public static Error BranchNotAllowed(string permission) => Error.From(ErrorCodes.Forbidden, detail: $"{permission} is not granted for that branch");

    /// <summary>The caller holds the permission in no branch at all.</summary>
    /// <param name="permission">The permission.</param>
    /// <returns>A <c>FORBIDDEN</c> error.</returns>
    public static Error NoBranchAccess(string permission) => Error.From(ErrorCodes.Forbidden, detail: permission);

    /// <summary>The business settings do not exist yet.</summary>
    /// <returns>The <c>SETUP_REQUIRED</c> error.</returns>
    public static Error SetupRequired() => Error.From(ErrorCodes.SetupRequired);

    /// <summary>The export job does not exist or belongs to another user.</summary>
    /// <returns>The <c>NOT_FOUND</c> error.</returns>
    public static Error ExportNotFound() => Error.NotFound("Export job not found");

    /// <summary>The 24-hour download window of the export passed.</summary>
    /// <returns>The <c>EXPORT_EXPIRED</c> error (410).</returns>
    public static Error ExportExpired() => Error.From(ErrorCodes.ExportExpired, detail: "The export file is only kept for 24 hours");

    /// <summary>The export has no file yet (pending, processing or failed).</summary>
    /// <param name="status">The status of the job.</param>
    /// <returns>The <c>EXPORT_NOT_READY</c> error (409).</returns>
    public static Error ExportNotReady(string status) => Error.From(ErrorCodes.ExportNotReady, detail: $"The export is {status}");
}
