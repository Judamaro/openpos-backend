// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>Read-only user lookup for other modules (cashier names in reports, cash sessions, receipts).</summary>
public interface IUserDirectory
{
    /// <summary>Looks up one user.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The user, or null when it does not exist.</returns>
    Task<UserSummary?> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Looks up several users at once.</summary>
    /// <param name="userIds">The user identifiers.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The users that exist, keyed by identifier.</returns>
    Task<IReadOnlyDictionary<Guid, UserSummary>> GetManyAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken = default);
}
