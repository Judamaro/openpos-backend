// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Persistence of refresh tokens (auth sessions).</summary>
public interface IAuthSessionRepository
{
    /// <summary>Starts tracking a new refresh token.</summary>
    /// <param name="session">The token row to add.</param>
    void Add(AuthSession session);

    /// <summary>Finds a refresh token by its hash.</summary>
    /// <param name="refreshHash">The hash of the presented token.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The token row, or null.</returns>
    Task<AuthSession?> FindByRefreshHashAsync(string refreshHash, CancellationToken cancellationToken);

    /// <summary>Atomically marks the token as used; false when it was already used or revoked (a concurrent refresh or a replay).</summary>
    /// <param name="sessionId">The token row identifier.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>True when this call marked the token as used.</returns>
    Task<bool> TryMarkUsedAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Revokes every token of a login session.</summary>
    /// <param name="familyId">The login session identifier.</param>
    /// <param name="now">The instant of the revocation.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>How many tokens were revoked.</returns>
    Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Revokes every token of a user.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="exceptFamilyId">A login session to keep, or null.</param>
    /// <param name="now">The instant of the revocation.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>How many tokens were revoked.</returns>
    Task<int> RevokeAllForUserAsync(Guid userId, Guid? exceptFamilyId, DateTimeOffset now, CancellationToken cancellationToken);
}
