// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Catalog of the expected errors of the cash reports and of the Z report (the codes are those of Annex C of the spec).</summary>
public static class CashReportErrors
{
    /// <summary>The Z report is produced only when the session is CLOSED.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error ZReportNotClosed() => Error.From(ErrorCodes.InvalidState, detail: "The Z report is produced when the session is CLOSED");

    /// <summary>The business is not configured yet.</summary>
    /// <returns>SETUP_REQUIRED.</returns>
    public static Error SetupRequired() => Error.From(ErrorCodes.SetupRequired);

    /// <summary>The user cannot read the cash reports at all.</summary>
    /// <returns>FORBIDDEN naming the missing permission.</returns>
    public static Error ReportsForbidden() => Error.From(ErrorCodes.Forbidden, detail: PermissionCodes.ReportsCashRead);

    /// <summary>A cashier asked for the sessions of another user (CAJ-03 RN-4).</summary>
    /// <returns>FORBIDDEN.</returns>
    public static Error OwnSessionsOnly() => Error.From(ErrorCodes.Forbidden, detail: "You can only see the sessions you opened");

    /// <summary>The start of the range is after its end.</summary>
    /// <returns>VALIDATION_FAILED on <c>from</c>.</returns>
    public static Error InvalidRange() => Error.Validation("from", "must not be after 'to'", "invalid_range");

    /// <summary>The range exceeds the maximum number of days.</summary>
    /// <param name="maxDays">The maximum number of days.</param>
    /// <returns>DATE_RANGE_TOO_LARGE.</returns>
    public static Error RangeTooLarge(int maxDays) => Error.From(ErrorCodes.DateRangeTooLarge, detail: $"The range cannot exceed {maxDays} days");

    /// <summary>The requested format is not json, csv or pdf.</summary>
    /// <returns>VALIDATION_FAILED on <c>format</c>.</returns>
    public static Error InvalidFormat() => Error.Validation("format", "must be json, csv or pdf", "invalid");
}
