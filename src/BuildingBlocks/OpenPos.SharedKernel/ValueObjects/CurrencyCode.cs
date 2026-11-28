// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>ISO 4217 alphabetic currency code (three uppercase letters).</summary>
public readonly record struct CurrencyCode
{
    private readonly string? _value;

    private CurrencyCode(string value) => _value = value;

    /// <summary>Gets the three-letter code; empty for a default instance.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>Validates and normalizes (trim, upper-case) a currency code.</summary>
    /// <param name="code">Raw code.</param>
    /// <returns>The code, or a validation error.</returns>
    public static Result<CurrencyCode> Create(string? code)
    {
        var normalized = code?.Trim().ToUpperInvariant();
        if (normalized is not { Length: 3 } || !normalized.All(letter => letter is >= 'A' and <= 'Z'))
        {
            return Error.Validation("currency", "must be a three-letter ISO 4217 code", "invalid_currency");
        }

        return new CurrencyCode(normalized);
    }

    /// <summary>Creates a currency code that is known to be valid, such as a constant.</summary>
    /// <param name="code">Raw code.</param>
    /// <returns>The currency code.</returns>
    /// <exception cref="DomainException">The code is invalid.</exception>
    public static CurrencyCode Of(string code)
    {
        var result = Create(code);
        return result.IsSuccess ? result.Value : throw new DomainException(result.Error);
    }

    /// <summary>Converts the code to its three-letter string.</summary>
    /// <param name="code">Currency code.</param>
    public static implicit operator string(CurrencyCode code) => code.Value;

    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>Currency definition with its number of minor units (COP 0, USD 2, KWD 3).</summary>
/// <param name="Code">ISO 4217 code.</param>
/// <param name="MinorUnits">Number of decimals of the currency.</param>
public sealed record Currency(CurrencyCode Code, int MinorUnits)
{
    /// <summary>Rounds an amount to the currency's minor units.</summary>
    /// <param name="amount">Amount to round.</param>
    /// <param name="mode">Midpoint rounding mode.</param>
    /// <returns>The rounded amount.</returns>
    public decimal Round(decimal amount, RoundingMode mode) => Rounding.Round(amount, MinorUnits, mode);
}
