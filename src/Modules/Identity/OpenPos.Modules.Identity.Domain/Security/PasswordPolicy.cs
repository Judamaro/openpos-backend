// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Domain.Security;

/// <summary>Everything the password policy needs to judge a password (SEG-03 RN-1).</summary>
public sealed record PasswordPolicyInput(
    string Password,
    string? Username,
    IReadOnlyCollection<string> BusinessNames,
    int MinLength,
    Func<string, bool> IsCompromised);

/// <summary>
/// 10 to 128 characters (Unicode, no composition rules); rejects passwords found in the local compromised list and those
/// containing the username or the business name.
/// </summary>
public static class PasswordPolicy
{
    public const int AbsoluteMinLength = 10;
    public const int MaxLength = 128;

    /// <summary>Shortest username or business name that is searched for inside a password (avoids rejecting everything for a 2-letter name).</summary>
    public const int MinNameLengthToCheck = 3;

    public static Result Validate(PasswordPolicyInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var password = input.Password ?? string.Empty;
        var length = new StringInfo(password).LengthInTextElements;
        var min = Math.Max(AbsoluteMinLength, input.MinLength);

        if (length < min)
        {
            return Error.From(ErrorCodes.PasswordTooShort, detail: $"The password must have at least {min} characters").WithExtension("min_length", min);
        }

        if (length > MaxLength)
        {
            return Error.Validation("password", $"must have at most {MaxLength} characters", "password_too_long");
        }

        if (input.IsCompromised(password))
        {
            return Error.From(ErrorCodes.PasswordCompromised, detail: "The password appears in a list of compromised passwords");
        }

        var normalized = Normalize(password);
        if (input.Username is { Length: >= MinNameLengthToCheck } username && normalized.Contains(Normalize(username), StringComparison.Ordinal))
        {
            return Error.From(ErrorCodes.PasswordContainsUsername, detail: "The password must not contain the username");
        }

        foreach (var name in input.BusinessNames)
        {
            var candidate = Normalize(name);
            if (candidate.Length >= MinNameLengthToCheck && normalized.Contains(candidate, StringComparison.Ordinal))
            {
                return Error.From(ErrorCodes.PasswordContainsUsername, detail: "The password must not contain the business name");
            }
        }

        return Result.Success();
    }

    /// <summary>Lowercase without accents or separators, so "Mi Tienda" matches "mitienda123".</summary>
    internal static string Normalize(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || !char.IsLetterOrDigit(c))
            {
                continue;
            }

            sb.Append(char.ToLowerInvariant(c));
        }

        return sb.ToString();
    }
}
