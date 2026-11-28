// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>Public API of Identity for modules that restrict data by the branch of a user's role assignments (reports, dashboard).</summary>
public interface IBranchScopeResolver
{
    /// <summary>Resolves where a user holds a permission: every branch, or the branches of the restricted role assignments.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="permission">The permission code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The scope.</returns>
    Task<BranchScope> ResolveAsync(Guid userId, string permission, CancellationToken cancellationToken = default);
}
