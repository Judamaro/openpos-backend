// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary>Semantic-version precedence (SemVer 2.0.0) for the <c>core_version</c> of an export bundle; build metadata after <c>+</c> is ignored.</summary>
internal static class CoreVersion
{
    /// <summary>Tells whether a version is strictly newer than another. A version that cannot be read (for example <c>unknown</c>) is never newer.</summary>
    /// <param name="candidate">The version written in the bundle.</param>
    /// <param name="running">The version of the running core.</param>
    /// <returns>True when <paramref name="candidate"/> has higher precedence than <paramref name="running"/>.</returns>
    public static bool IsNewer(string? candidate, string? running)
    {
        if (!TryParse(candidate, out var newer) || !TryParse(running, out var current))
        {
            return false;
        }

        for (var index = 0; index < 3; index++)
        {
            if (newer.Numbers[index] != current.Numbers[index])
            {
                return newer.Numbers[index] > current.Numbers[index];
            }
        }

        return ComparePreRelease(newer.PreRelease, current.PreRelease) > 0;
    }

    private static int ComparePreRelease(string[] left, string[] right)
    {
        // A version without pre-release identifiers is greater than any pre-release of the same numbers.
        if (left.Length == 0 || right.Length == 0)
        {
            return right.Length.CompareTo(left.Length);
        }

        for (var index = 0; index < Math.Min(left.Length, right.Length); index++)
        {
            var leftNumeric = long.TryParse(left[index], NumberStyles.None, CultureInfo.InvariantCulture, out var leftNumber);
            var rightNumeric = long.TryParse(right[index], NumberStyles.None, CultureInfo.InvariantCulture, out var rightNumber);
            var compared = (leftNumeric, rightNumeric) switch
            {
                (true, true) => leftNumber.CompareTo(rightNumber),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(left[index], right[index]),
            };
            if (compared != 0)
            {
                return compared;
            }
        }

        return left.Length.CompareTo(right.Length);
    }

    private static bool TryParse(string? version, out (long[] Numbers, string[] PreRelease) parsed)
    {
        parsed = default;
        var text = version?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var plus = text.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            text = text[..plus];
        }

        var dash = text.IndexOf('-', StringComparison.Ordinal);
        var core = dash >= 0 ? text[..dash] : text;
        var preRelease = dash >= 0 ? text[(dash + 1)..].Split('.') : [];
        var parts = core.Split('.');
        var numbers = new long[3];
        if (parts.Length is < 1 or > 4)
        {
            return false;
        }

        for (var index = 0; index < Math.Min(parts.Length, 3); index++)
        {
            if (!long.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]))
            {
                return false;
            }
        }

        parsed = (numbers, preRelease);
        return true;
    }
}
