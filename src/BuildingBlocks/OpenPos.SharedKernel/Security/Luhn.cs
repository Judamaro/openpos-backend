// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Security;

/// <summary>Luhn (mod 10) checksum used to recognise payment card numbers.</summary>
public static class Luhn
{
    /// <summary>Returns true when <paramref name="digits"/> (ASCII digits only) passes the Luhn check.</summary>
    /// <param name="digits">Candidate number, digits only.</param>
    /// <returns>True when the checksum is valid.</returns>
    public static bool IsValid(ReadOnlySpan<char> digits)
    {
        if (digits.Length < 2)
        {
            return false;
        }

        var sum = 0;
        var doubleIt = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var c = digits[i];
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }

            var d = c - '0';
            if (doubleIt)
            {
                d *= 2;
                if (d > 9)
                {
                    d -= 9;
                }
            }

            sum += d;
            doubleIt = !doubleIt;
        }

        return sum % 10 == 0;
    }
}
