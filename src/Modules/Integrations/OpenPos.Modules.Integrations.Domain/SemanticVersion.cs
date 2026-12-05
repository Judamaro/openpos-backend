// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>A Semantic Versioning 2.0 version (<c>major.minor.patch[-prerelease][+build]</c>) with its precedence rules.</summary>
public sealed partial record SemanticVersion : IComparable<SemanticVersion>
{
    private SemanticVersion(long major, long minor, long patch, string[] prerelease)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        PreRelease = prerelease;
    }

    /// <summary>Gets the major number.</summary>
    public long Major { get; }

    /// <summary>Gets the minor number.</summary>
    public long Minor { get; }

    /// <summary>Gets the patch number.</summary>
    public long Patch { get; }

    /// <summary>Gets the dot-separated identifiers of the prerelease part (empty for a release).</summary>
    public IReadOnlyList<string> PreRelease { get; }

    /// <summary>Gets a value indicating whether the version has a prerelease part.</summary>
    public bool IsPreRelease => PreRelease.Count > 0;

    /// <summary>Parses a version; build metadata (<c>+...</c>) is ignored as the specification says.</summary>
    /// <param name="text">The version text.</param>
    /// <param name="version">Receives the version.</param>
    /// <returns>True when the text is a valid SemVer 2.0 version.</returns>
    public static bool TryParse(string? text, out SemanticVersion version)
    {
        version = null!;
        var match = text is null ? null : Pattern().Match(text.Trim());
        if (match is not { Success: true } || !long.TryParse(match.Groups["major"].Value, out var major) || !long.TryParse(match.Groups["minor"].Value, out var minor) || !long.TryParse(match.Groups["patch"].Value, out var patch))
        {
            return false;
        }

        var pre = match.Groups["pre"].Success ? match.Groups["pre"].Value.Split('.') : [];
        version = new SemanticVersion(major, minor, patch, pre);
        return true;
    }

    /// <summary>Parses a range operand that may omit the minor and the patch (<c>1</c>, <c>1.2</c>); the missing numbers are zero.</summary>
    /// <param name="text">The operand.</param>
    /// <param name="version">Receives the version.</param>
    /// <returns>True when the operand is valid.</returns>
    internal static bool TryParsePartial(string text, out SemanticVersion version)
    {
        var core = text.Split(['-', '+'], 2)[0];
        var parts = core.Split('.').Length;
        var padded = parts switch { 1 => text.Insert(core.Length, ".0.0"), 2 => text.Insert(core.Length, ".0"), _ => text };
        return TryParse(padded, out version);
    }

    /// <summary>The version without its prerelease part.</summary>
    /// <returns>A release version with the same major, minor and patch.</returns>
    public SemanticVersion WithoutPreRelease() => new(Major, Minor, Patch, []);

    /// <inheritdoc />
    public int CompareTo(SemanticVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var core = Major.CompareTo(other.Major);
        core = core != 0 ? core : Minor.CompareTo(other.Minor);
        core = core != 0 ? core : Patch.CompareTo(other.Patch);
        if (core != 0)
        {
            return core;
        }

        if (!IsPreRelease || !other.IsPreRelease)
        {
            return IsPreRelease == other.IsPreRelease ? 0 : (IsPreRelease ? -1 : 1);
        }

        for (var i = 0; i < Math.Min(PreRelease.Count, other.PreRelease.Count); i++)
        {
            var result = CompareIdentifier(PreRelease[i], other.PreRelease[i]);
            if (result != 0)
            {
                return result;
            }
        }

        return PreRelease.Count.CompareTo(other.PreRelease.Count);
    }

    /// <summary>Whether this version has lower precedence than another.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns>True when <paramref name="left"/> precedes <paramref name="right"/>.</returns>
    public static bool operator <(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) < 0;

    /// <summary>Whether this version has higher precedence than another.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns>True when <paramref name="left"/> follows <paramref name="right"/>.</returns>
    public static bool operator >(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) > 0;

    /// <summary>Whether this version has lower or equal precedence.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns>True when <paramref name="left"/> does not follow <paramref name="right"/>.</returns>
    public static bool operator <=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) <= 0;

    /// <summary>Whether this version has higher or equal precedence.</summary>
    /// <param name="left">The first version.</param>
    /// <param name="right">The second version.</param>
    /// <returns>True when <paramref name="left"/> does not precede <paramref name="right"/>.</returns>
    public static bool operator >=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) >= 0;

    /// <inheritdoc />
    public bool Equals(SemanticVersion? other) => other is not null && CompareTo(other) == 0;

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, string.Join('.', PreRelease));

    /// <inheritdoc />
    public override string ToString() => $"{Major}.{Minor}.{Patch}" + (IsPreRelease ? "-" + string.Join('.', PreRelease) : string.Empty);

    private static int CompareIdentifier(string left, string right)
    {
        var leftNumeric = long.TryParse(left, out var leftNumber);
        var rightNumeric = long.TryParse(right, out var rightNumber);
        if (leftNumeric && rightNumeric)
        {
            return leftNumber.CompareTo(rightNumber);
        }

        if (leftNumeric != rightNumeric)
        {
            return leftNumeric ? -1 : 1;
        }

        return string.CompareOrdinal(left, right);
    }

    [GeneratedRegex(@"^(?<major>0|[1-9]\d*)\.(?<minor>0|[1-9]\d*)\.(?<patch>0|[1-9]\d*)(?:-(?<pre>(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*)(?:\.(?:0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*))*))?(?:\+[0-9a-zA-Z-]+(?:\.[0-9a-zA-Z-]+)*)?$")]
    private static partial Regex Pattern();
}
