// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Services;

/// <summary>Options of the Sync module, bound from the <c>Sync</c> configuration section.</summary>
public sealed class SyncOptions
{
    /// <summary>Name of the configuration section.</summary>
    public const string Section = "Sync";

    /// <summary>
    /// Gets or sets the ECDSA P-256 private key (PEM) that signs the offline bundles. It lives outside the database. A <c>\n</c> written as two characters
    /// (as environment files do) is read as a line break. Generate one with: <c>openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt</c>.
    /// </summary>
    public string? BundleSigningKey { get; set; }

    /// <summary>Normalizes the configured PEM.</summary>
    /// <param name="value">The configured text.</param>
    /// <returns>The PEM with real line breaks, or null when nothing is configured.</returns>
    public static string? NormalizePem(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : (value.Contains('\n', StringComparison.Ordinal) ? value : value.Replace("\\n", "\n", StringComparison.Ordinal)).Trim() + "\n";
}
