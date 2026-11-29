// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain.Security;

/// <summary>
/// 10 to 128 characters (Unicode, no composition rules); rejects passwords found in the local compromised list and those
/// containing the username or the business name.
/// </summary>
public static class PasswordPolicy
{
    /// <summary>The shortest minimum length an administrator can configure.</summary>
    public const int AbsoluteMinLength = 10;
    /// <summary>The longest accepted password.</summary>
    public const int MaxLength = 128;

    /// <summary>Shortest username or business name that is searched for inside a password (avoids rejecting everything for a 2-letter name).</summary>
    public const int MinNameLengthToCheck = 3;

    /// <summary>Judges a password against the policy.</summary>
    /// <param name="input">The password and what it is judged against.</param>
    /// <returns>Success, or the first violated rule.</returns>
    public static Result Validate(PasswordPolicyInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var password = input.Password ?? string.Empty;
        var length = new StringInfo(password).LengthInTextElements;
        var min = Math.Max(AbsoluteMinLength, input.MinLength);

        if (length < min)
        {
            return PasswordErrors.TooShort(min);
        }

        if (length > MaxLength)
        {
            return PasswordErrors.TooLong(MaxLength);
        }

        if (input.IsCompromised(password))
        {
            return PasswordErrors.Compromised();
        }

        var normalized = Normalize(password);
        if (input.Username is { Length: >= MinNameLengthToCheck } username && normalized.Contains(Normalize(username), StringComparison.Ordinal))
        {
            return PasswordErrors.ContainsUsername();
        }

        foreach (var name in input.BusinessNames)
        {
            var candidate = Normalize(name);
            if (candidate.Length >= MinNameLengthToCheck && normalized.Contains(candidate, StringComparison.Ordinal))
            {
                return PasswordErrors.ContainsBusinessName();
            }
        }

        return Result.Success();
    }

    /// <summary>Lowercase without accents or separators, so "Mi Tienda" matches "mitienda123".</summary>
    internal static string Normalize(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark || !char.IsLetterOrDigit(character))
            {
                continue;
            }

            sb.Append(char.ToLowerInvariant(character));
        }

        return sb.ToString();
    }
}
