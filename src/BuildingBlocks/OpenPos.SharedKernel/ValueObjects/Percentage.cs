// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Percentage between 0 and 100 with at most two decimals (spec POS-03).</summary>
public readonly record struct Percentage
{
    private Percentage(decimal value) => Value = value;

    public decimal Value { get; }

    /// <summary>The percentage as a multiplicative factor (10% → 0.10).</summary>
    public decimal Factor => Value / 100m;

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

    public decimal Of(decimal amount) => amount * Factor;

    public override string ToString() => Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%";
}
