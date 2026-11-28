// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Amount in a specific currency. Arithmetic across different currencies is rejected.</summary>
/// <param name="Amount">Numeric amount.</param>
/// <param name="Currency">Currency of the amount.</param>
public readonly record struct Money(decimal Amount, CurrencyCode Currency) : IComparable<Money>
{
    /// <summary>Gets a zero amount in the given currency.</summary>
    public static Money Zero(CurrencyCode currency) => new(0m, currency);

    /// <summary>Gets a value indicating whether the amount is zero.</summary>
    public bool IsZero => Amount == 0m;

    /// <summary>Rounds the amount to the given minor units.</summary>
    /// <param name="minorUnits">Number of decimals.</param>
    /// <param name="mode">Midpoint rounding mode.</param>
    /// <returns>The rounded money.</returns>
    public Money Round(int minorUnits, RoundingMode mode) => this with { Amount = Rounding.Round(Amount, minorUnits, mode) };

    /// <summary>Returns the amount with the opposite sign.</summary>
    /// <returns>The negated money.</returns>
    public Money Negate() => this with { Amount = -Amount };

    /// <summary>Adds two amounts of the same currency.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>The sum.</returns>
    /// <exception cref="DomainException">The currencies differ.</exception>
    public static Money operator +(Money left, Money right) => Combine(left, right, static (leftAmount, rightAmount) => leftAmount + rightAmount);

    /// <summary>Subtracts two amounts of the same currency.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>The difference.</returns>
    /// <exception cref="DomainException">The currencies differ.</exception>
    public static Money operator -(Money left, Money right) => Combine(left, right, static (leftAmount, rightAmount) => leftAmount - rightAmount);

    /// <summary>Scales an amount.</summary>
    /// <param name="money">Amount to scale.</param>
    /// <param name="factor">Multiplier.</param>
    /// <returns>The scaled money.</returns>
    public static Money operator *(Money money, decimal factor) => money with { Amount = money.Amount * factor };

    /// <summary>Negates an amount.</summary>
    /// <param name="money">Amount to negate.</param>
    /// <returns>The negated money.</returns>
    public static Money operator -(Money money) => money.Negate();

    /// <inheritdoc />
    /// <exception cref="DomainException">The currencies differ.</exception>
    public int CompareTo(Money other)
    {
        EnsureSameCurrency(this, other);
        return Amount.CompareTo(other.Amount);
    }

    /// <summary>Determines whether <paramref name="left"/> is less than <paramref name="right"/>.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>True when less.</returns>
    public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

    /// <summary>Determines whether <paramref name="left"/> is greater than <paramref name="right"/>.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>True when greater.</returns>
    public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

    /// <summary>Determines whether <paramref name="left"/> is less than or equal to <paramref name="right"/>.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>True when less or equal.</returns>
    public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

    /// <summary>Determines whether <paramref name="left"/> is greater than or equal to <paramref name="right"/>.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>True when greater or equal.</returns>
    public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

    /// <inheritdoc />
    public override string ToString() => $"{Amount.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture)} {Currency}";

    private static Money Combine(Money left, Money right, Func<decimal, decimal, decimal> operation)
    {
        EnsureSameCurrency(left, right);
        return left with { Amount = operation(left.Amount, right.Amount) };
    }

    private static void EnsureSameCurrency(Money left, Money right)
    {
        if (left.Currency != right.Currency)
        {
            throw new DomainException(Error.From(ErrorCodes.ValidationFailed, detail: $"currency mismatch: {left.Currency} vs {right.Currency}"));
        }
    }
}
