// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>Business-wide sales settings (single row): the layaway rules of PAG-03 RN-7.</summary>
public sealed class SalesSettings : AuditedRow
{
    /// <summary>Required by Entity Framework Core.</summary>
    private SalesSettings()
    {
    }

    /// <summary>Gets the key of the single settings row (always 1).</summary>
    public short Id { get; private set; } = 1;

    /// <summary>Gets the minimum deposit of a layaway, as a percentage of the total (0 up to, not including, 100).</summary>
    public decimal LayawayMinDepositPercent { get; private set; } = LayawayRules.DefaultMinDepositPercent;

    /// <summary>Gets the days a layaway lasts when the request gives no expiry (1 to 365).</summary>
    public int LayawayDays { get; private set; } = LayawayRules.DefaultDays;

    /// <summary>Gets the user that made the last update, if known.</summary>
    public Guid? UpdatedBy { get; private set; }

    /// <summary>Creates the default settings.</summary>
    /// <returns>Settings with the defaults of the spec.</returns>
    public static SalesSettings Defaults() => new();

    /// <summary>Applies a partial update; a null value keeps the current one.</summary>
    /// <param name="minDepositPercent">The new minimum deposit percentage, or null.</param>
    /// <param name="days">The new days of a layaway, or null.</param>
    /// <param name="by">The user.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or a validation error (nothing changes then).</returns>
    public Result Update(decimal? minDepositPercent, int? days, Guid? by, DateTimeOffset now)
    {
        if (minDepositPercent is { } percent && !LayawayRules.IsValidPercent(percent))
        {
            return Error.Validation("layaway_min_deposit_percent", "must be at least 0 and less than 100 with at most 2 decimals", "invalid");
        }

        if (days is { } value && !LayawayRules.IsValidDays(value))
        {
            return Error.Validation("layaway_days", $"must be between 1 and {LayawayRules.MaxDays}", "invalid");
        }

        LayawayMinDepositPercent = minDepositPercent ?? LayawayMinDepositPercent;
        LayawayDays = days ?? LayawayDays;
        UpdatedAt = now;
        UpdatedBy = by;
        return Result.Success();
    }
}
