// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts;

/// <summary>Public API used by Organization when a terminal is revoked (CFG-04).</summary>
public interface ISessionRevocation
{
    /// <summary>Revokes every auth session (refresh token family) bound to the terminal.</summary>
    /// <param name="terminalId">The revoked terminal.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>How many sessions were revoked.</returns>
    Task<int> RevokeTerminalSessionsAsync(Guid terminalId, CancellationToken cancellationToken = default);
}
