// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Rounding of midpoint values (spec CFG-01 <c>rounding_mode</c>).</summary>
public enum RoundingMode
{
    /// <summary>Midpoints round away from zero (2.5 → 3, -2.5 → -3).</summary>
    HalfUp = 0,

    /// <summary>Midpoints round to the nearest even digit (banker's rounding).</summary>
    HalfEven = 1,
}
