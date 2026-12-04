// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>Pure rules of the layaway ("separado", PAG-03): the minimum deposit, the expiry and the settings ranges.</summary>
public static class LayawayRules
{
    /// <summary>The default minimum deposit, as a percentage of the total (RN-1).</summary>
    public const decimal DefaultMinDepositPercent = 20m;

    /// <summary>The default number of days a layaway lasts (RN-5).</summary>
    public const int DefaultDays = 30;

    /// <summary>The most days a layaway can last.</summary>
    public const int MaxDays = 365;

    /// <summary>The smallest deposit that opens a layaway: <c>total x percent / 100</c>, rounded half away from zero to the minor units of the currency.</summary>
    /// <param name="total">The total of the sale.</param>
    /// <param name="percent">The minimum deposit percentage (0 up to, not including, 100).</param>
    /// <param name="minorUnits">The decimals of the currency.</param>
    /// <returns>The smallest accepted deposit.</returns>
    public static decimal MinimumDeposit(decimal total, decimal percent, int minorUnits) =>
        decimal.Round(total * percent / 100m, minorUnits, MidpointRounding.AwayFromZero);

    /// <summary>When a layaway that does not say otherwise expires (RN-5).</summary>
    /// <param name="now">The instant the layaway starts.</param>
    /// <param name="days">The settings of the business, <c>layaway_days</c>.</param>
    /// <returns>The expiry.</returns>
    public static DateTimeOffset DefaultExpiry(DateTimeOffset now, int days) => now.AddDays(days);

    /// <summary>Whether the layaway is past its expiry (it is never cancelled by itself, RN-5).</summary>
    /// <param name="expiresAt">The expiry of the layaway.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>True when expired.</returns>
    public static bool IsExpired(DateTimeOffset? expiresAt, DateTimeOffset now) => expiresAt is { } at && at < now;

    /// <summary>What still has to be paid of a layaway.</summary>
    /// <param name="payable">The total to be paid (total plus the cash rounding, zero until completion).</param>
    /// <param name="paid">What was paid so far, net of change.</param>
    /// <returns>The balance, never negative.</returns>
    public static decimal Balance(decimal payable, decimal paid) => Math.Max(payable - paid, 0m);

    /// <summary>Whether a percentage is valid for the settings.</summary>
    /// <param name="percent">The percentage.</param>
    /// <returns>True from 0 up to, not including, 100 with at most two decimals (a deposit of 100 would be the whole sale, which is a complete, not a layaway).</returns>
    public static bool IsValidPercent(decimal percent) => percent is >= 0m and < 100m && decimal.Round(percent, 2) == percent;

    /// <summary>Whether a number of days is valid for the settings.</summary>
    /// <param name="days">The days.</param>
    /// <returns>True within 1 to 365.</returns>
    public static bool IsValidDays(int days) => days is >= 1 and <= MaxDays;
}
