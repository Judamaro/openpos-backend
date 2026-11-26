// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Domain;

/// <summary>NIT of Colombia with the DIAN check digit (dígito de verificación).</summary>
public static class ColombianNit
{
    private static readonly int[] Weights = [3, 7, 13, 17, 19, 23, 29, 37, 41, 43, 47, 53, 59, 67, 71];

    /// <summary>The check digit DIAN assigns to a NIT body of 1 to 15 digits.</summary>
    public static int CheckDigit(string body)
    {
        ArgumentException.ThrowIfNullOrEmpty(body);
        var sum = 0;
        for (var i = 0; i < body.Length; i++)
        {
            var digit = body[body.Length - 1 - i] - '0';
            sum += digit * Weights[i];
        }

        var remainder = sum % 11;
        return remainder is 0 or 1 ? remainder : 11 - remainder;
    }

    /// <summary>
    /// Accepts <c>900123456-8</c>, <c>900.123.456-8</c> or <c>9001234568</c> (last digit is the check digit) and returns the canonical
    /// <c>900123456-8</c>; null when the format or the check digit is wrong. The body must have 6 to 10 digits.
    /// </summary>
    public static string? TryNormalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim().Replace(".", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        string body;
        string verifier;
        var dash = text.IndexOf('-', StringComparison.Ordinal);
        if (dash >= 0)
        {
            body = text[..dash];
            verifier = text[(dash + 1)..];
        }
        else
        {
            if (text.Length < 2)
            {
                return null;
            }

            body = text[..^1];
            verifier = text[^1..];
        }

        if (body.Length is < 6 or > 10 || verifier.Length != 1 || !body.All(char.IsAsciiDigit) || !char.IsAsciiDigit(verifier[0]))
        {
            return null;
        }

        return CheckDigit(body) == verifier[0] - '0' ? $"{body}-{verifier}" : null;
    }
}
