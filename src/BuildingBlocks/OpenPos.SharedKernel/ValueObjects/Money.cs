// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Amount in a specific currency. Arithmetic across different currencies is rejected.</summary>
public readonly record struct Money(decimal Amount, CurrencyCode Currency) : IComparable<Money>
{
    public static Money Zero(CurrencyCode currency) => new(0m, currency);

    public bool IsZero => Amount == 0m;

    public Money Round(int minorUnits, RoundingMode mode) => this with { Amount = Rounding.Round(Amount, minorUnits, mode) };

    public Money Negate() => this with { Amount = -Amount };

    public static Money operator +(Money left, Money right) => Combine(left, right, static (a, b) => a + b);

    public static Money operator -(Money left, Money right) => Combine(left, right, static (a, b) => a - b);

    public static Money operator *(Money money, decimal factor) => money with { Amount = money.Amount * factor };

    public static Money operator -(Money money) => money.Negate();

    public int CompareTo(Money other)
    {
        EnsureSameCurrency(this, other);
        return Amount.CompareTo(other.Amount);
    }

    public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

    public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

    public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

    public override string ToString() => $"{Amount.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture)} {Currency}";

    private static Money Combine(Money left, Money right, Func<decimal, decimal, decimal> op)
    {
        EnsureSameCurrency(left, right);
        return left with { Amount = op(left.Amount, right.Amount) };
    }

    private static void EnsureSameCurrency(Money left, Money right)
    {
        if (left.Currency != right.Currency)
        {
            throw new DomainException(Error.From(ErrorCodes.ValidationFailed, detail: $"currency mismatch: {left.Currency} vs {right.Currency}"));
        }
    }
}
