// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Converts an instant to the business-local calendar date used to evaluate rate validity.</summary>
public static class BusinessCalendar
{
    /// <summary>Gets the calendar date of an instant in a time zone.</summary>
    /// <param name="instantUtc">The instant.</param>
    /// <param name="timezoneId">The IANA or Windows id of the business time zone.</param>
    /// <returns>The local date.</returns>
    public static DateOnly LocalDate(DateTimeOffset instantUtc, string timezoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timezoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instantUtc, zone).DateTime);
    }
}
