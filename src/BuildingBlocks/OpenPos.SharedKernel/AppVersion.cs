// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel;

/// <summary>The version of the running product, stamped at build time from the git tag (MinVer) and the commit.</summary>
public static class AppVersion
{
    private const string Unknown = "unknown";

    /// <summary>Gets the SemVer version without build metadata, e.g. <c>0.1.0-alpha.0.3</c> or <c>1.2.0</c>.</summary>
    public static string Version { get; }

    /// <summary>Gets the git commit the build was made from, or <see langword="null"/> when it is not known.</summary>
    public static string? Commit { get; }

    /// <summary>Gets the full informational version, e.g. <c>1.2.0+abc123</c>; written to <c>core_version</c> of every backup.</summary>
    public static string Informational { get; }

    static AppVersion()
    {
        var informational = ReadInformational(System.Reflection.Assembly.GetEntryAssembly())
            ?? ReadInformational(typeof(AppVersion).Assembly)
            ?? typeof(AppVersion).Assembly.GetName().Version?.ToString();
        (Version, Commit, Informational) = Parse(informational);
    }

    /// <summary>Splits an informational version into its SemVer part and its build metadata (the commit).</summary>
    /// <param name="informational">The <c>AssemblyInformationalVersion</c>, e.g. <c>0.1.0-alpha.0.3+abc123</c>; may be null or blank.</param>
    /// <returns>The version without metadata, the commit (null when there is no <c>+</c> part) and the full string; <c>unknown</c> when blank.</returns>
    public static (string Version, string? Commit, string Informational) Parse(string? informational)
    {
        if (string.IsNullOrWhiteSpace(informational))
        {
            return (Unknown, null, Unknown);
        }

        var trimmed = informational.Trim();
        var plus = trimmed.IndexOf('+', StringComparison.Ordinal);
        if (plus < 0)
        {
            return (trimmed, null, trimmed);
        }

        var version = trimmed[..plus];
        var commit = trimmed[(plus + 1)..];
        return (version.Length == 0 ? Unknown : version, commit.Length == 0 ? null : commit, trimmed);
    }

    private static string? ReadInformational(System.Reflection.Assembly? assembly) =>
        assembly?.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;
}
