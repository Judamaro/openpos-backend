// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>Day cuts in the business time zone (REP-01 RN-4: a sale belongs to the day of its <c>completed_at</c> in the zone of the business).</summary>
/// <param name="zone">The business time zone.</param>
public sealed class BusinessCalendar(TimeZoneInfo zone)
{
    /// <summary>Creates a calendar from an IANA zone id.</summary>
    /// <param name="timezoneId">The IANA zone, for example <c>America/Bogota</c>.</param>
    /// <returns>The calendar.</returns>
    public static BusinessCalendar For(string timezoneId) => new(TimeZoneInfo.FindSystemTimeZoneById(timezoneId));

    /// <summary>Gets the zone.</summary>
    public TimeZoneInfo Zone => zone;

    /// <summary>The local calendar day of an instant.</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The day in the business zone.</returns>
    public DateOnly DayOf(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);

    /// <summary>The local hour (0-23) of an instant.</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The hour in the business zone.</returns>
    public int HourOf(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, zone).Hour;

    /// <summary>The instant at which a local day starts (00:00 local).</summary>
    /// <param name="day">The day.</param>
    /// <returns>The UTC instant.</returns>
    public DateTimeOffset StartOf(DateOnly day) => new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), zone), TimeSpan.Zero);

    /// <summary>The Monday of the ISO week of a day.</summary>
    /// <param name="day">The day.</param>
    /// <returns>The Monday on or before the day.</returns>
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}
