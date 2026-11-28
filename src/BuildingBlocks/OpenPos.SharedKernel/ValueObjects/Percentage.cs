// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Percentage between 0 and 100 with at most two decimals (spec POS-03).</summary>
public readonly record struct Percentage
{
    private Percentage(decimal value) => Value = value;

    /// <summary>Gets the percentage, from 0 to 100.</summary>
    public decimal Value { get; }

    /// <summary>The percentage as a multiplicative factor (10% → 0.10).</summary>
    public decimal Factor => Value / 100m;

    /// <summary>Validates a percentage.</summary>
    /// <param name="value">Percentage between 0 and 100 with at most two decimals.</param>
    /// <returns>The percentage, or a validation error.</returns>
    public static Result<Percentage> Create(decimal value)
    {
        if (value is < 0m or > 100m)
        {
            return Error.Validation("percentage", "must be between 0 and 100", "out_of_range");
        }

        if (decimal.Round(value, 2) != value)
        {
            return Error.Validation("percentage", "at most 2 decimals are allowed", "too_many_decimals");
        }

        return new Percentage(value);
    }

    /// <summary>Applies the percentage to an amount.</summary>
    /// <param name="amount">Base amount.</param>
    /// <returns>The portion of <paramref name="amount"/> the percentage represents.</returns>
    public decimal Of(decimal amount) => amount * Factor;

    /// <inheritdoc />
    public override string ToString() => Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%";
}
