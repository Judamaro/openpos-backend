// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Tests;

public sealed class BusinessCalendarTests
{
    private readonly BusinessCalendar _bogota = BusinessCalendar.For("America/Bogota");

    [Fact]
    public void DayOf_JustBeforeLocalMidnight_BelongsToThePreviousDay()
    {
        var instant = new DateTimeOffset(2026, 3, 10, 4, 59, 59, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 3, 9), _bogota.DayOf(instant));
    }

    [Fact]
    public void DayOf_AtLocalMidnight_StartsTheNextDay()
    {
        var instant = new DateTimeOffset(2026, 3, 10, 5, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 3, 10), _bogota.DayOf(instant));
    }

    [Fact]
    public void StartOf_ForADay_IsFiveHoursAheadOfUtcInBogota()
    {
        Assert.Equal(new DateTimeOffset(2026, 3, 10, 5, 0, 0, TimeSpan.Zero), _bogota.StartOf(new DateOnly(2026, 3, 10)));
    }

    [Fact]
    public void HourOf_UsesTheBusinessZone()
    {
        Assert.Equal(23, _bogota.HourOf(new DateTimeOffset(2026, 3, 10, 4, 30, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData(2026, 11, 28, 2026, 11, 23)]
    [InlineData(2026, 11, 23, 2026, 11, 23)]
    [InlineData(2026, 11, 29, 2026, 11, 23)]
    public void WeekStart_AnyDay_IsTheMondayOfItsWeek(int year, int month, int day, int mondayYear, int mondayMonth, int mondayDay)
    {
        Assert.Equal(new DateOnly(mondayYear, mondayMonth, mondayDay), BusinessCalendar.WeekStart(new DateOnly(year, month, day)));
    }
}
