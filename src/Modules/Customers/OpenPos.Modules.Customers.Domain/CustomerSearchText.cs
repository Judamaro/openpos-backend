// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text;

namespace OpenPos.Modules.Customers.Domain;

/// <summary>The accent- and case-insensitive text the customer search runs over (CLI-01): name, document, phone and e-mail.</summary>
public static class CustomerSearchText
{
    public static string Build(string fullName, string? documentNumber, string? phoneE164, string? email)
    {
        var parts = new List<string> { Fold(fullName) };
        if (!string.IsNullOrEmpty(documentNumber))
        {
            parts.Add(Fold(documentNumber));
            var digits = Digits(documentNumber);
            if (digits.Length > 0 && digits != Fold(documentNumber))
            {
                parts.Add(digits);
            }
        }

        if (!string.IsNullOrEmpty(phoneE164))
        {
            var digits = Digits(phoneE164);
            parts.Add(digits);
            if (digits.StartsWith("57", StringComparison.Ordinal) && digits.Length > 8)
            {
                parts.Add(digits[2..]);
            }
        }

        if (!string.IsNullOrEmpty(email))
        {
            parts.Add(Fold(email));
        }

        return string.Join(' ', parts);
    }

    /// <summary>The words to look for in <see cref="Build"/>'s output: folded, and a phone-like query reduced to its digits.</summary>
    public static IReadOnlyList<string> QueryTerms(string? query)
    {
        var folded = Fold(query ?? string.Empty);
        if (folded.Length == 0)
        {
            return [];
        }

        var digits = Digits(folded);
        if (digits.Length >= 3 && folded.All(c => char.IsAsciiDigit(c) || c is ' ' or '+' or '-' or '(' or ')' or '.'))
        {
            return [digits];
        }

        return [.. folded.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }

    /// <summary>Lower case, without diacritics.</summary>
    public static string Fold(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var text = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                text.Append(char.ToLowerInvariant(c));
            }
        }

        return text.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string Digits(string value) => new(value.Where(char.IsAsciiDigit).ToArray());
}
