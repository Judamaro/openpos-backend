// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Write-side persistence of roles.</summary>
public interface IRoleRepository
{
    /// <summary>Starts tracking a new role.</summary>
    /// <param name="role">The role to add.</param>
    void Add(Role role);

    /// <summary>Marks a role for deletion.</summary>
    /// <param name="role">The role to remove.</param>
    void Remove(Role role);

    /// <summary>The role with its permissions, tracked.</summary>
    /// <param name="id">The role identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The role, or null when it does not exist.</returns>
    Task<Role?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Finds a role by its code.</summary>
    /// <param name="code">The role code.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The role with its permissions, or null.</returns>
    Task<Role?> GetByCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>Loads several roles at once.</summary>
    /// <param name="ids">The role identifiers.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The roles that exist, with their permissions.</returns>
    Task<IReadOnlyList<Role>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Increments <c>perm_version</c> of every user holding the role, so their tokens become stale.</summary>
    /// <param name="roleId">The role identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the versions were bumped.</returns>
    Task BumpPermVersionForRoleAsync(Guid roleId, CancellationToken cancellationToken);

    /// <summary>Finds the codes that are not in the permission catalog.</summary>
    /// <param name="codes">The codes to check.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The unknown codes, ordered.</returns>
    Task<IReadOnlyList<string>> GetUnknownPermissionCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);
}
