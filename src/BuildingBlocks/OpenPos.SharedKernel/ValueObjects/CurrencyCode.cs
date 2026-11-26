// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>ISO 4217 alphabetic currency code (three uppercase letters).</summary>
public readonly record struct CurrencyCode
{
    private readonly string? _value;

    private CurrencyCode(string value) => _value = value;

    public string Value => _value ?? string.Empty;

    public static Result<CurrencyCode> Create(string? code)
    {
        var normalized = code?.Trim().ToUpperInvariant();
        if (normalized is not { Length: 3 } || !normalized.All(c => c is >= 'A' and <= 'Z'))
        {
            return Error.Validation("currency", "must be a three-letter ISO 4217 code", "invalid_currency");
        }

        return new CurrencyCode(normalized);
    }

    public static CurrencyCode Of(string code)
    {
        var result = Create(code);
        return result.IsSuccess ? result.Value : throw new DomainException(result.Error);
    }

    public override string ToString() => Value;

    public static implicit operator string(CurrencyCode code) => code.Value;
}

/// <summary>Currency definition with its number of minor units (COP 0, USD 2, KWD 3).</summary>
public sealed record Currency(CurrencyCode Code, int MinorUnits)
{
    public decimal Round(decimal amount, RoundingMode mode) => Rounding.Round(amount, MinorUnits, mode);
}
