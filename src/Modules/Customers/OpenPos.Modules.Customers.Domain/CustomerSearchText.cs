// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>The accent- and case-insensitive text the customer search runs over (CLI-01): name, document, phone and e-mail.</summary>
public static class CustomerSearchText
{
    /// <summary>Builds the searchable text of a customer: folded name, document (also its digits), phone digits (also without the +57 prefix) and e-mail.</summary>
    /// <param name="fullName">The full name.</param>
    /// <param name="documentNumber">The identity document number, if any.</param>
    /// <param name="phoneE164">The phone in E.164 format, if any.</param>
    /// <param name="email">The e-mail address, if any.</param>
    /// <returns>The space-separated search text.</returns>
    public static string Build(string fullName, string? documentNumber, string? phoneE164, string? email)
    {
        List<string> parts = [Fold(fullName)];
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
    /// <param name="query">What the user typed.</param>
    /// <returns>The terms that must all appear in the search text; empty for an empty query.</returns>
    public static IReadOnlyList<string> QueryTerms(string? query)
    {
        var folded = Fold(query ?? string.Empty);
        if (folded.Length == 0)
        {
            return [];
        }

        var digits = Digits(folded);
        if (digits.Length >= 3 && folded.All(character => char.IsAsciiDigit(character) || character is ' ' or '+' or '-' or '(' or ')' or '.'))
        {
            return [digits];
        }

        return [.. folded.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }

    /// <summary>Lower case, without diacritics.</summary>
    /// <param name="value">The text to fold.</param>
    /// <returns>The folded text.</returns>
    public static string Fold(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var text = new StringBuilder(decomposed.Length);
        foreach (char character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                text.Append(char.ToLowerInvariant(character));
            }
        }

        return text.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string Digits(string value) => new(value.Where(char.IsAsciiDigit).ToArray());
}
