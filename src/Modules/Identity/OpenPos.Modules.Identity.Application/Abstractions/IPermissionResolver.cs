// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Loads effective permissions from the database, cached by (user, branch, perm_version).</summary>
public interface IPermissionResolver
{
    /// <summary>Resolves the permissions of a user in a branch.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="branchId">The branch, or null for all branches.</param>
    /// <param name="permVersion">The permission version of the access token; part of the cache key.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The effective permissions and limits.</returns>
    Task<EffectivePermissions> ResolveAsync(Guid userId, Guid? branchId, int permVersion, CancellationToken cancellationToken);
}
