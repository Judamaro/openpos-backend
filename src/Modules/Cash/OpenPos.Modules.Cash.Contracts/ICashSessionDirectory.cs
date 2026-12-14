// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>Lets other modules find cash sessions by who opened them (ADR 0017 §15). A plain read in the caller's transaction.</summary>
public interface ICashSessionDirectory
{
    /// <summary>
    /// The ids of the cash sessions a user opened (<c>opened_by</c>), whatever their state, optionally limited to the ones that overlap
    /// the period <c>[from, to)</c>: opened before <paramref name="to"/> and not closed before <paramref name="from"/>.
    /// </summary>
    /// <param name="userId">The user that opened them.</param>
    /// <param name="from">The start of the period (inclusive), or null for no lower bound.</param>
    /// <param name="to">The end of the period (exclusive), or null for no upper bound.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The session ids.</returns>
    Task<IReadOnlyList<Guid>> GetSessionIdsOpenedByAsync(Guid userId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken = default);
}
