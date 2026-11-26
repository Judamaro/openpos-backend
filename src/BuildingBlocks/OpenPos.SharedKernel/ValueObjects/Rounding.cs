// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Decimal rounding helpers. Never uses floating point.</summary>
public static class Rounding
{
    /// <summary>Rounds to <paramref name="minorUnits"/> decimals (0 for COP, 2 for USD, 3 for KWD).</summary>
    public static decimal Round(decimal value, int minorUnits, RoundingMode mode)
    {
        if (minorUnits is < 0 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(minorUnits), "minor units must be between 0 and 10");
        }

        return decimal.Round(value, minorUnits, ToMidpoint(mode));
    }

    /// <summary>Rounds to the nearest multiple of <paramref name="increment"/> (e.g. 11930 with 50 gives 11950).</summary>
    public static decimal RoundToIncrement(decimal value, decimal increment, RoundingMode mode)
    {
        if (increment <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(increment), "increment must be positive");
        }

        return decimal.Round(value / increment, 0, ToMidpoint(mode)) * increment;
    }

    private static MidpointRounding ToMidpoint(RoundingMode mode) => mode switch
    {
        RoundingMode.HalfUp => MidpointRounding.AwayFromZero,
        RoundingMode.HalfEven => MidpointRounding.ToEven,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };
}
