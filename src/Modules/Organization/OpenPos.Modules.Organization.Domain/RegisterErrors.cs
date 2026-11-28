// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Catalog of the expected errors of cash registers (the codes are those of Annex C of the spec).</summary>
public static class RegisterErrors
{
    /// <summary>The register does not exist (or is not active when a code is issued for it).</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Register not found");
}
