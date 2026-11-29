// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Serializes every change that could remove the last administrator (spec CFG-02 RN-3, concurrency test).</summary>
public interface IAdminGuard
{
    /// <summary>Takes a transaction-scoped advisory lock; call it before reading anything the check depends on.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the lock is held.</returns>
    Task LockAsync(CancellationToken cancellationToken);

    /// <summary>Active (not disabled) users holding the admin role on at least one assignment, other than <paramref name="exceptUserId"/>.</summary>
    /// <param name="exceptUserId">The user being changed.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>How many other active administrators exist.</returns>
    Task<int> CountOtherActiveAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken);
}
