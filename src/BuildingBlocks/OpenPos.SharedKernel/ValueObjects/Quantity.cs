// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Quantity with at most three decimals (spec: decimal(19,3)). May be negative for signed stock movements.</summary>
/// <param name="Value">Numeric quantity.</param>
public readonly record struct Quantity(decimal Value) : IComparable<Quantity>
{
    /// <summary>Maximum number of decimals.</summary>
    public const int Scale = 3;

    /// <summary>Gets the zero quantity.</summary>
    public static Quantity Zero => default;

    /// <summary>Validates a quantity.</summary>
    /// <param name="value">Quantity with at most three decimals.</param>
    /// <returns>The quantity, or an <see cref="ErrorCodes.InvalidQuantity"/> error.</returns>
    public static Result<Quantity> Create(decimal value) =>
        decimal.Round(value, Scale) != value
            ? Error.From(ErrorCodes.InvalidQuantity, detail: "at most 3 decimals are allowed")
            : new Quantity(value);

    /// <summary>Adds two quantities.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>The sum.</returns>
    public static Quantity operator +(Quantity left, Quantity right) => new(left.Value + right.Value);

    /// <summary>Subtracts two quantities.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>The difference.</returns>
    public static Quantity operator -(Quantity left, Quantity right) => new(left.Value - right.Value);

    /// <inheritdoc />
    public int CompareTo(Quantity other) => Value.CompareTo(other.Value);

    /// <inheritdoc />
    public override string ToString() => Value.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
}
