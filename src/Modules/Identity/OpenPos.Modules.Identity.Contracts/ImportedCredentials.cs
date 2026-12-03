// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>
/// The stand-in for a credential that a data import (<c>pos import-full</c>) could not carry over: the export never contains hashes, so a user that arrives
/// from another installation has a value that no password hasher can parse, hence never verifies, until an administrator resets the password.
/// </summary>
public static class ImportedCredentials
{
    /// <summary>The prefix of every placeholder (it starts with <c>!</c>, which is not part of any PHC hash string).</summary>
    public const string Prefix = "!imported:";

    /// <summary>The SQL expression that produces a distinct placeholder per row (used as a temporary column default while the import loads).</summary>
    public const string PlaceholderSql = "'" + Prefix + "' || gen_random_uuid()::text";

    /// <summary>Tells whether a stored hash is an import placeholder.</summary>
    /// <param name="hash">The stored hash.</param>
    /// <returns>True when the value is a placeholder, not a hash.</returns>
    public static bool IsPlaceholder(string? hash) => hash is not null && hash.StartsWith(Prefix, StringComparison.Ordinal);
}
