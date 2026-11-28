// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Persistence port of the branch aggregate.</summary>
public interface IBranchRepository
{
    /// <summary>Tracks a new branch.</summary>
    /// <param name="branch">The branch to insert.</param>
    void Add(Branch branch);

    /// <summary>The branch (tracked), or null.</summary>
    /// <param name="id">Identifier of the branch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The branch, or null when it does not exist.</returns>
    Task<Branch?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Every branch ordered by name, not tracked.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The branches.</returns>
    Task<IReadOnlyList<Branch>> ListAsync(CancellationToken cancellationToken);
}
