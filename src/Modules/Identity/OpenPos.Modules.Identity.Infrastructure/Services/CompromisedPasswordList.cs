// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>The local list of compromised passwords: an embedded gzip text resource, one lowercase password per line, loaded once.</summary>
internal sealed class CompromisedPasswordList : ICompromisedPasswordList
{
    private readonly Lazy<HashSet<string>> _passwords = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <inheritdoc />
    public bool Contains(string password) => !string.IsNullOrEmpty(password) && _passwords.Value.Contains(password.ToLowerInvariant());

    /// <summary>Gets the number of passwords in the list.</summary>
    internal int Count => _passwords.Value.Count;

    private static HashSet<string> Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(name => name.EndsWith("compromised-passwords.txt.gz", StringComparison.Ordinal));
        using var gzip = new GZipStream(assembly.GetManifestResourceStream(resource)!, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        var set = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { Length: > 0 } line)
        {
            set.Add(line);
        }

        return set;
    }
}
