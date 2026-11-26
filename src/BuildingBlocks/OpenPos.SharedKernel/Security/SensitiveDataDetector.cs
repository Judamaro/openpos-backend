// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Security;

/// <summary>A suspected payment card number found inside a text.</summary>
public readonly record struct PanMatch(int Start, int Length, string Digits)
{
    public string Last4 => Digits[^4..];
}

/// <summary>
/// Finds payment card numbers (PAN) in free text (spec PAG-05): runs of 13 to 19 digits, optionally grouped
/// by single spaces or dashes, that pass the Luhn check.
/// </summary>
public static class SensitiveDataDetector
{
    public const int MinPanDigits = 13;
    public const int MaxPanDigits = 19;

    public static bool ContainsPan(string? text) => !string.IsNullOrEmpty(text) && Find(text).Count > 0;

    public static IReadOnlyList<PanMatch> Find(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        List<PanMatch>? matches = null;
        var i = 0;
        while (i < text.Length)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                i++;
                continue;
            }

            // Maximal run: digits possibly separated by one space or dash between two digits.
            var start = i;
            var end = i;
            var digits = new System.Text.StringBuilder();
            var j = i;
            while (j < text.Length)
            {
                if (char.IsAsciiDigit(text[j]))
                {
                    digits.Append(text[j]);
                    end = j;
                    j++;
                }
                else if (text[j] is ' ' or '-' && j + 1 < text.Length && char.IsAsciiDigit(text[j + 1]) && digits.Length > 0)
                {
                    j++;
                }
                else
                {
                    break;
                }
            }

            if (digits.Length is >= MinPanDigits and <= MaxPanDigits && Luhn.IsValid(digits.ToString()))
            {
                (matches ??= []).Add(new PanMatch(start, end - start + 1, digits.ToString()));
            }

            i = end + 1;
        }

        return matches ?? (IReadOnlyList<PanMatch>)[];
    }
}
