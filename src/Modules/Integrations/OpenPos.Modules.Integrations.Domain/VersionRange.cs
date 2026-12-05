// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>
/// A version range as written in <c>core_compat</c>: space-separated comparators that all must hold (<c>&gt;=0.5.0 &lt;1.0.0</c>). The operators are
/// <c>&gt;= &gt; &lt;= &lt; =</c>, <c>^</c> (compatible with: nothing changes left of the first non-zero number) and <c>~</c> (patch-level changes); a bare
/// version means <c>=</c> and <c>*</c> matches anything. Versions are compared by SemVer precedence (a prerelease precedes its release).
/// </summary>
public sealed class VersionRange
{
    private readonly List<(string Operator, SemanticVersion Version)> _comparators;

    private VersionRange(List<(string Operator, SemanticVersion Version)> comparators) => _comparators = comparators;

    /// <summary>Parses a range.</summary>
    /// <param name="text">The range text.</param>
    /// <param name="range">Receives the range.</param>
    /// <returns>True when the text is a valid range.</returns>
    public static bool TryParse(string? text, out VersionRange range)
    {
        range = null!;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var comparators = new List<(string, SemanticVersion)>();
        foreach (var token in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (token == "*")
            {
                continue;
            }

            var operatorLength = token.Length >= 2 && token[1] == '=' && (token[0] is '>' or '<') ? 2 : (token[0] is '>' or '<' or '=' or '^' or '~' ? 1 : 0);
            var op = token[..operatorLength];
            if (!SemanticVersion.TryParsePartial(token[operatorLength..], out var version))
            {
                return false;
            }

            switch (op)
            {
                case "^":
                    comparators.Add((">=", version));
                    comparators.Add(("<", CaretCeiling(version)));
                    break;
                case "~":
                    comparators.Add((">=", version));
                    comparators.Add(("<", SemanticVersion.TryParse($"{version.Major}.{version.Minor + 1}.0", out var next) ? next : version));
                    break;
                default:
                    comparators.Add((op.Length == 0 ? "=" : op, version));
                    break;
            }
        }

        range = new VersionRange(comparators);
        return true;
    }

    /// <summary>Whether a version satisfies every comparator.</summary>
    /// <param name="version">The version.</param>
    /// <returns>True when the version is inside the range.</returns>
    public bool Satisfies(SemanticVersion version) =>
        _comparators.All(comparator => comparator.Operator switch
        {
            ">=" => version >= comparator.Version,
            ">" => version > comparator.Version,
            "<=" => version <= comparator.Version,
            "<" => version < comparator.Version,
            _ => version.CompareTo(comparator.Version) == 0,
        });

    /// <summary>Checks a plugin range against the running core version. A development build (<c>0.0.0-*</c>, or a version that cannot be read) is compared without its prerelease part.</summary>
    /// <param name="range">The <c>core_compat</c> range.</param>
    /// <param name="coreVersion">The running version (<c>AppVersion.Version</c>).</param>
    /// <returns>True when the core is inside the range.</returns>
    public static bool IsCompatibleWithCore(VersionRange range, string coreVersion)
    {
        if (!SemanticVersion.TryParse(coreVersion, out var core))
        {
            SemanticVersion.TryParse("0.0.0", out core);
        }

        if (core is { Major: 0, Minor: 0, Patch: 0, IsPreRelease: true })
        {
            core = core.WithoutPreRelease();
        }

        return range.Satisfies(core);
    }

    private static SemanticVersion CaretCeiling(SemanticVersion version)
    {
        var text = version.Major > 0 ? $"{version.Major + 1}.0.0" : version.Minor > 0 ? $"0.{version.Minor + 1}.0" : $"0.0.{version.Patch + 1}";
        SemanticVersion.TryParse(text, out var ceiling);
        return ceiling;
    }
}
