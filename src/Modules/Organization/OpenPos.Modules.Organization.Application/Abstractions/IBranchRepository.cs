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

    /// <summary>The branches ordered by name, not tracked.</summary>
    /// <param name="status">Optional status filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The branches.</returns>
    Task<IReadOnlyList<Branch>> ListAsync(BranchStatus? status, CancellationToken cancellationToken);

    /// <summary>Whether a branch (active or not) has the code, compared case-insensitively.</summary>
    /// <param name="code">The code to look for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the code is taken.</returns>
    Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken);

    /// <summary>The main branch (tracked), or null.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The main branch, or null before the setup.</returns>
    Task<Branch?> GetMainAsync(CancellationToken cancellationToken);
}
