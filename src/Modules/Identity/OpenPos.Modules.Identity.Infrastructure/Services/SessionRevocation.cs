// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>Revokes the sessions of a terminal (<see cref="ISessionRevocation" />).</summary>
/// <param name="session">The database session.</param>
/// <param name="clock">The clock.</param>
internal sealed class SessionRevocation(IDbSession session, IClock clock) : ISessionRevocation
{
    /// <inheritdoc />
    public Task<int> RevokeTerminalSessionsAsync(Guid terminalId, CancellationToken cancellationToken = default) =>
        session.ExecuteAsync(
            "UPDATE identity.auth_sessions SET revoked_at = @now WHERE terminal_id = @terminalId AND revoked_at IS NULL",
            new { terminalId, now = clock.UtcNow.UtcDateTime },
            cancellationToken);
}
