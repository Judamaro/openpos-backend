// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Attempt log behind the DB-backed lockouts (user, IP and PIN). Writes are immediate on the session connection.</summary>
public interface IAttemptStore
{
    /// <summary>Records a password login attempt.</summary>
    /// <param name="attempt">The attempt.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the attempt was written.</returns>
    Task RecordLoginAsync(LoginAttempt attempt, CancellationToken cancellationToken);

    /// <summary>Counts the failed password logins of a user.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="since">Only failures at or after this instant count.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The number of failures.</returns>
    Task<int> CountUserFailuresSinceAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Instants of the failed password logins from the IP since <paramref name="since"/>, newest first (at most 200).</summary>
    /// <param name="ip">The IP address.</param>
    /// <param name="since">Only failures at or after this instant are returned.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The instants of the failures.</returns>
    Task<IReadOnlyList<DateTimeOffset>> GetIpFailuresSinceAsync(string ip, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Records a PIN attempt.</summary>
    /// <param name="attempt">The attempt.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the attempt was written.</returns>
    Task RecordPinAsync(PinAttempt attempt, CancellationToken cancellationToken);

    /// <summary>Instants of the failed PINs of the scope since <paramref name="since"/>, newest first (at most 200).</summary>
    /// <param name="scopeKey">The scope key, see <see cref="PinAttempt.ScopeKey" />.</param>
    /// <param name="since">Only failures at or after this instant are returned.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The instants of the failures.</returns>
    Task<IReadOnlyList<DateTimeOffset>> GetPinFailuresSinceAsync(string scopeKey, DateTimeOffset since, CancellationToken cancellationToken);
}
