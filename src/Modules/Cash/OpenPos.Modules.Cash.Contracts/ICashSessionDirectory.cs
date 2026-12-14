// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>Lets other modules find cash sessions by who opened them (ADR 0017 §15). A plain read in the caller's transaction.</summary>
public interface ICashSessionDirectory
{
    /// <summary>
    /// The ids of the cash sessions a user opened (<c>opened_by</c>), whatever their state, optionally limited to the ones opened before
    /// <paramref name="openedBefore"/>. There is no lower bound: a sale synced late is completed after its session closed.
    /// </summary>
    /// <param name="userId">The user that opened them.</param>
    /// <param name="openedBefore">Only sessions opened before this instant (exclusive), or null for every session.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The session ids.</returns>
    Task<IReadOnlyList<Guid>> GetSessionIdsOpenedByAsync(Guid userId, DateTimeOffset? openedBefore, CancellationToken cancellationToken = default);
}
