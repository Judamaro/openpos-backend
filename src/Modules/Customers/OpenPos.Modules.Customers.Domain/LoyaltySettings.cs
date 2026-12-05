// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>Business-wide loyalty program (single row, CLI-03 RN-1): whether it is on, how much is spent per point earned and what a point is worth.</summary>
public sealed class LoyaltySettings : AuditedRow
{
    /// <summary>Default of <see cref="AmountPerPoint"/>.</summary>
    public const decimal DefaultAmountPerPoint = 1000m;

    /// <summary>Default of <see cref="PointValue"/>.</summary>
    public const decimal DefaultPointValue = 10m;

    /// <summary>Required by Entity Framework Core.</summary>
    private LoyaltySettings()
    {
    }

    /// <summary>Gets the key of the single settings row (always 1).</summary>
    public short Id { get; private set; } = 1;

    /// <summary>Gets a value indicating whether the program is enabled.</summary>
    public bool Enabled { get; private set; }

    /// <summary>Gets how much of the total paid earns one point.</summary>
    public decimal AmountPerPoint { get; private set; } = DefaultAmountPerPoint;

    /// <summary>Gets what one point is worth when redeemed.</summary>
    public decimal PointValue { get; private set; } = DefaultPointValue;

    /// <summary>Gets the fewest points that can be redeemed in a sale.</summary>
    public int MinPointsToRedeem { get; private set; }

    /// <summary>Gets the user that made the last update, if known.</summary>
    public Guid? UpdatedBy { get; private set; }

    /// <summary>Creates the default settings (the program off).</summary>
    /// <returns>The defaults of the spec.</returns>
    public static LoyaltySettings Defaults() => new();

    /// <summary>Applies a partial update; a null value keeps the current one.</summary>
    /// <param name="enabled">Whether the program is on.</param>
    /// <param name="amountPerPoint">The new amount per point.</param>
    /// <param name="pointValue">The new value of a point.</param>
    /// <param name="minPointsToRedeem">The new minimum to redeem.</param>
    /// <param name="by">The user.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or a validation error (nothing changes then).</returns>
    public Result Update(bool? enabled, decimal? amountPerPoint, decimal? pointValue, int? minPointsToRedeem, Guid? by, DateTimeOffset now)
    {
        if (amountPerPoint is { } amount && !LoyaltyRules.IsValidRate(amount))
        {
            return Error.Validation("amount_per_point", "must be greater than zero, with at most 4 decimals", "invalid");
        }

        if (pointValue is { } value && !LoyaltyRules.IsValidRate(value))
        {
            return Error.Validation("point_value", "must be greater than zero, with at most 4 decimals", "invalid");
        }

        if (minPointsToRedeem is < 0 or > LoyaltyRules.MaxPoints)
        {
            return Error.Validation("min_points_to_redeem", "must be zero or positive", "invalid");
        }

        Enabled = enabled ?? Enabled;
        AmountPerPoint = amountPerPoint ?? AmountPerPoint;
        PointValue = pointValue ?? PointValue;
        MinPointsToRedeem = minPointsToRedeem ?? MinPointsToRedeem;
        UpdatedAt = now;
        UpdatedBy = by;
        return Result.Success();
    }

    /// <summary>Projects the settings into the value the contract gives to Sales.</summary>
    /// <returns>The program.</returns>
    public LoyaltyProgramView ToView() => new(Enabled, AmountPerPoint, PointValue, MinPointsToRedeem);
}

/// <summary>The loyalty program rules as the domain sees them.</summary>
/// <param name="Enabled">Whether the program is on.</param>
/// <param name="AmountPerPoint">How much of the total paid earns one point.</param>
/// <param name="PointValue">What a point is worth when redeemed.</param>
/// <param name="MinPointsToRedeem">The fewest points that can be redeemed.</param>
public sealed record LoyaltyProgramView(bool Enabled, decimal AmountPerPoint, decimal PointValue, int MinPointsToRedeem);
