// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.ValueObjects;

/// <summary>Phone number normalized to E.164 (<c>+573001234567</c>).</summary>
public readonly record struct PhoneNumber
{
    /// <summary>Country calling code assumed for national numbers (Colombia).</summary>
    public const string DefaultCountryCode = "57";

    private PhoneNumber(string e164) => E164 = e164;

    /// <summary>Gets the number in E.164 format.</summary>
    public string E164 { get; }

    /// <summary>
    /// Normalizes <paramref name="input"/>. Numbers starting with <c>+</c> or <c>00</c> are taken as international;
    /// others receive <paramref name="defaultCountryCode"/> (Colombia, +57, by default).
    /// </summary>
    /// <param name="input">Raw number, possibly with spaces, dashes, dots or parentheses.</param>
    /// <param name="defaultCountryCode">Calling code (digits only) applied to national numbers.</param>
    /// <returns>The normalized number, or a validation error.</returns>
    public static Result<PhoneNumber> Create(string? input, string defaultCountryCode = DefaultCountryCode)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Invalid();
        }

        var trimmed = input.Trim();
        var international = trimmed.StartsWith('+');
        var digits = new string(trimmed.Where(char.IsAsciiDigit).ToArray());

        if (trimmed.Any(character => !char.IsAsciiDigit(character) && character is not ('+' or ' ' or '-' or '(' or ')' or '.')))
        {
            return Invalid();
        }

        if (!international && digits.StartsWith("00", StringComparison.Ordinal))
        {
            international = true;
            digits = digits[2..];
        }

        if (!international)
        {
            digits = defaultCountryCode + digits.TrimStart('0');
        }

        if (digits.Length is < 8 or > 15 || digits[0] == '0')
        {
            return Invalid();
        }

        return new PhoneNumber("+" + digits);
    }

    /// <inheritdoc />
    public override string ToString() => E164 ?? string.Empty;

    private static Error Invalid() => Error.Validation("phone", "must be a valid phone number", "invalid_phone");
}
