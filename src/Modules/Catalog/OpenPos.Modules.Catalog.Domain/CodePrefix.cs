// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Normalization of category SKU prefixes (the <c>BEB</c> of <c>BEB-0042</c>).</summary>
public static class CodePrefix
{
    /// <summary>Maximum number of characters of a prefix.</summary>
    public const int MaxLength = 8;

    /// <summary>Normalizes a prefix to upper-case ASCII letters and digits, at most <see cref="MaxLength"/> characters.</summary>
    /// <param name="raw">The prefix as typed; accents and other characters are dropped.</param>
    /// <returns>The normalized prefix; empty when nothing usable remains.</returns>
    public static string Normalize(string? raw)
    {
        var builder = new StringBuilder();
        foreach (var character in (raw ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsAsciiLetterOrDigit(character))
            {
                builder.Append(char.ToUpperInvariant(character));
            }
        }

        return builder.Length > MaxLength ? builder.ToString(0, MaxLength) : builder.ToString();
    }

    /// <summary>Default prefix: the first three letters of the name ("Bebidas" gives BEB); CAT when the name has none.</summary>
    /// <param name="name">The category name.</param>
    /// <returns>The default prefix.</returns>
    public static string FromName(string name)
    {
        var letters = new string(Normalize(name).Where(char.IsAsciiLetter).ToArray());
        return letters.Length == 0 ? "CAT" : letters[..Math.Min(3, letters.Length)];
    }
}
