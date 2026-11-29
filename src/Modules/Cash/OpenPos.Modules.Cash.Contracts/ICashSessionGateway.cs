// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>
/// Gate that Sales passes through before it sells in a session (CAJ-01 RN-4, CAJ-02 RN-1). Runs in the caller's transaction.
/// </summary>
public interface ICashSessionGateway
{
    /// <summary>The OPEN or CLOSING session of the register, or null when there is none.</summary>
    /// <param name="registerId">The register.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The session, or <c>null</c>.</returns>
    Task<CashSessionInfo?> GetOpenSessionForRegisterAsync(Guid registerId, CancellationToken cancellationToken = default);

    /// <summary>A session by id, whatever its state.</summary>
    /// <param name="sessionId">The session.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The session, or <c>null</c> when it does not exist.</returns>
    Task<CashSessionInfo?> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the session row <c>FOR SHARE</c> until the caller's transaction ends (so <c>start-closing</c>, which needs it
    /// <c>FOR UPDATE</c>, waits for the sales in flight and a sale that arrives afterwards sees CLOSING) and checks:
    /// NO_OPEN_CASH_SESSION (unknown session), CASH_SESSION_CLOSED (CLOSING or CLOSED), and the shared-session rule: a cashier other than
    /// the opener needs the register to allow shared sessions and <paramref name="canUseSharedSessions"/> (permission
    /// <c>cash.session.use_shared</c>), otherwise FORBIDDEN. Succeeds with the session.
    /// </summary>
    /// <param name="sessionId">The session the sale goes to.</param>
    /// <param name="cashierId">The cashier that sells.</param>
    /// <param name="canUseSharedSessions">Whether the cashier holds <c>cash.session.use_shared</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The session, or the error that prevents selling in it.</returns>
    Task<Result<CashSessionInfo>> EnsureCanSellAsync(Guid sessionId, Guid cashierId, bool canUseSharedSessions, CancellationToken cancellationToken = default);
}
