// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Catalog of the expected errors of branches (the codes are those of Annex C of the spec).</summary>
public static class BranchErrors
{
    /// <summary>The branch does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Branch not found");
}
