// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Quantity with at most three decimals (spec: decimal(19,3)). May be negative for signed stock movements.</summary>
public readonly record struct Quantity(decimal Value) : IComparable<Quantity>
{
    public const int Scale = 3;

    public static Quantity Zero => default;

    public static Result<Quantity> Create(decimal value) =>
        decimal.Round(value, Scale) != value
            ? Error.From(ErrorCodes.InvalidQuantity, detail: "at most 3 decimals are allowed")
            : new Quantity(value);

    public static Quantity operator +(Quantity left, Quantity right) => new(left.Value + right.Value);

    public static Quantity operator -(Quantity left, Quantity right) => new(left.Value - right.Value);

    public int CompareTo(Quantity other) => Value.CompareTo(other.Value);

    public override string ToString() => Value.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
}
