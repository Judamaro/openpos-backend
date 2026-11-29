// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests.Pricing;

/// <summary>Exact fractions: the reference implementation never touches a rounding error before the explicit rounding steps.</summary>
public readonly struct Rational : IComparable<Rational>, IEquatable<Rational>
{
    public Rational(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero)
        {
            throw new DivideByZeroException();
        }

        if (denominator.Sign < 0)
        {
            numerator = -numerator;
            denominator = -denominator;
        }

        var gcd = BigInteger.GreatestCommonDivisor(BigInteger.Abs(numerator), denominator);
        Numerator = gcd.IsOne || gcd.IsZero ? numerator : numerator / gcd;
        _denominator = gcd.IsOne || gcd.IsZero ? denominator : denominator / gcd;
    }

    public BigInteger Numerator { get; }

    private readonly BigInteger _denominator;

    /// <summary>Always positive (a default value is zero).</summary>
    public BigInteger Denominator => _denominator.IsZero ? BigInteger.One : _denominator;

    public static Rational Zero => new(0, 1);

    public static Rational One => new(1, 1);

    public static Rational From(decimal value)
    {
        var bits = decimal.GetBits(value);
        var scale = (bits[3] >> 16) & 0xFF;
        var mantissa = (new BigInteger((uint)bits[2]) << 64) | (new BigInteger((uint)bits[1]) << 32) | new BigInteger((uint)bits[0]);
        if (value < 0)
        {
            mantissa = -mantissa;
        }

        return new Rational(mantissa, BigInteger.Pow(10, scale));
    }

    public static Rational Parse(string text) => From(decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture));

    public static Rational operator +(Rational a, Rational b) => new((a.Numerator * b.Denominator) + (b.Numerator * a.Denominator), a.Denominator * b.Denominator);

    public static Rational operator -(Rational a, Rational b) => new((a.Numerator * b.Denominator) - (b.Numerator * a.Denominator), a.Denominator * b.Denominator);

    public static Rational operator *(Rational a, Rational b) => new(a.Numerator * b.Numerator, a.Denominator * b.Denominator);

    public static Rational operator /(Rational a, Rational b) => new(a.Numerator * b.Denominator, a.Denominator * b.Numerator);

    public static Rational operator -(Rational a) => new(-a.Numerator, a.Denominator);

    public static bool operator <(Rational a, Rational b) => a.CompareTo(b) < 0;

    public static bool operator >(Rational a, Rational b) => a.CompareTo(b) > 0;

    public static bool operator <=(Rational a, Rational b) => a.CompareTo(b) <= 0;

    public static bool operator >=(Rational a, Rational b) => a.CompareTo(b) >= 0;

    public static bool operator ==(Rational a, Rational b) => a.CompareTo(b) == 0;

    public static bool operator !=(Rational a, Rational b) => a.CompareTo(b) != 0;

    public static Rational Min(Rational a, Rational b) => a <= b ? a : b;

    public static Rational Max(Rational a, Rational b) => a >= b ? a : b;

    public int CompareTo(Rational other) => (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);

    public bool Equals(Rational other) => CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is Rational other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Numerator, Denominator);

    /// <summary>Rounds to <paramref name="minorUnits"/> decimals, midpoints away from zero (<paramref name="halfEven"/> false) or to the even digit.</summary>
    public Rational Round(int minorUnits, bool halfEven)
    {
        var scale = BigInteger.Pow(10, minorUnits);
        var scaled = new Rational(Numerator * scale, Denominator);
        var negative = scaled.Numerator.Sign < 0;
        var n = BigInteger.Abs(scaled.Numerator);
        var d = scaled.Denominator;
        var q = BigInteger.DivRem(n, d, out var r);
        var twice = r * 2;
        if (twice > d || (twice == d && (!halfEven || !q.IsEven)))
        {
            q += 1;
        }

        return new Rational(negative ? -q : q, scale);
    }

    /// <summary>Only values already rounded to at most 10 decimals are converted, so the quotient is exact.</summary>
    public decimal ToDecimal() => (decimal)Numerator / (decimal)Denominator;

    public override string ToString() => $"{Numerator}/{Denominator}";
}
