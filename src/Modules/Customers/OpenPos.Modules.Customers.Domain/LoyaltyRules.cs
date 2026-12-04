// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>Pure rules of the loyalty program (CLI-03): the earn arithmetic, the redemption value and the balance checks.</summary>
public static class LoyaltyRules
{
    /// <summary>The largest amount of points of a line or a balance.</summary>
    public const int MaxPoints = 1_000_000_000;

    /// <summary>Whether a rate (amount per point or value of a point) is valid: positive, at most 4 decimals and within the money range.</summary>
    /// <param name="rate">The rate.</param>
    /// <returns><c>true</c> when valid.</returns>
    public static bool IsValidRate(decimal rate) => rate > 0m && decimal.Round(rate, 4) == rate && rate <= CreditRules.MaxAmount;

    /// <summary>The points a sale earns: <c>floor(basis / amount_per_point)</c> (CLI-03 RN-2). The basis is the total net of what was paid with STORE_CREDIT.</summary>
    /// <param name="basis">The amount that earns points; zero or negative earns nothing.</param>
    /// <param name="amountPerPoint">How much earns one point.</param>
    /// <returns>The points, zero or more.</returns>
    public static int Earned(decimal basis, decimal amountPerPoint)
    {
        if (basis <= 0m || amountPerPoint <= 0m)
        {
            return 0;
        }

        var points = decimal.Floor(basis / amountPerPoint);
        return points >= MaxPoints ? MaxPoints : (int)points;
    }

    /// <summary>Whether a balance of points is inside the allowed range, <c>-MaxPoints</c> to <c>MaxPoints</c>.</summary>
    /// <param name="balance">The balance, computed in 64 bits so it cannot wrap.</param>
    /// <returns><c>true</c> when inside the range.</returns>
    public static bool IsValidBalance(long balance) => balance is >= -MaxPoints and <= MaxPoints;

    /// <summary>Caps the points of an earn so the balance does not go over <see cref="MaxPoints"/>.</summary>
    /// <param name="balance">The balance before the earn.</param>
    /// <param name="earned">The points the sale earns.</param>
    /// <returns>The points to credit: <c>max(0, min(earned, MaxPoints - balance))</c>.</returns>
    public static int CapEarn(int balance, int earned) => (int)Math.Max(0L, Math.Min(earned, (long)MaxPoints - balance));

    /// <summary>Clamps a balance computed in 64 bits to the allowed range so it never wraps.</summary>
    /// <param name="balance">The balance.</param>
    /// <returns>The balance inside <c>-MaxPoints</c> to <c>MaxPoints</c>.</returns>
    public static int ClampBalance(long balance) => (int)Math.Clamp(balance, -MaxPoints, MaxPoints);

    /// <summary>The discount that redeeming points gives.</summary>
    /// <param name="points">The points.</param>
    /// <param name="pointValue">What a point is worth.</param>
    /// <returns>The amount, <c>points x point_value</c>.</returns>
    public static decimal Value(int points, decimal pointValue) => points * pointValue;

    /// <summary>Checks that a customer can redeem points (RN-3): the program is on, the points are positive, reach the minimum and do not exceed the balance.</summary>
    /// <param name="program">The program.</param>
    /// <param name="balance">The balance of points of the customer.</param>
    /// <param name="points">The points to redeem.</param>
    /// <returns>Success, LOYALTY_DISABLED, a validation error or INSUFFICIENT_POINTS.</returns>
    public static Result CheckRedeem(LoyaltyProgramView program, int balance, int points)
    {
        if (!program.Enabled)
        {
            return CustomerErrors.LoyaltyDisabled();
        }

        if (points is <= 0 or > MaxPoints)
        {
            return CustomerErrors.PointsInvalid();
        }

        return points > balance || points < program.MinPointsToRedeem
            ? CustomerErrors.InsufficientPoints(balance, program.MinPointsToRedeem, points)
            : Result.Success();
    }
}
