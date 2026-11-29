// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Decimal rounding helpers. Never uses floating point.</summary>
public static class Rounding
{
    /// <summary>Rounds to <paramref name="minorUnits"/> decimals (0 for COP, 2 for USD, 3 for KWD).</summary>
    /// <param name="value">Value to round.</param>
    /// <param name="minorUnits">Number of decimals, from 0 to 10.</param>
    /// <param name="mode">Midpoint rounding mode.</param>
    /// <returns>The rounded value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minorUnits"/> is out of range or <paramref name="mode"/> is unknown.</exception>
    public static decimal Round(decimal value, int minorUnits, RoundingMode mode)
    {
        if (minorUnits is < 0 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(minorUnits), "minor units must be between 0 and 10");
        }

        return decimal.Round(value, minorUnits, ToMidpoint(mode));
    }

    /// <summary>Rounds to the nearest multiple of <paramref name="increment"/> (e.g. 11930 with 50 gives 11950).</summary>
    /// <param name="value">Value to round.</param>
    /// <param name="increment">Positive increment.</param>
    /// <param name="mode">Midpoint rounding mode.</param>
    /// <returns>The rounded value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="increment"/> is not positive.</exception>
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
