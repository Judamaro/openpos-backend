// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts;

/// <summary>Lets other modules ask whether a register is in use by a cash session (CFG-04 RN-7). Runs in the caller's transaction.</summary>
public interface ICashSessionProbe
{
    /// <summary>Whether the register has an OPEN or CLOSING cash session.</summary>
    /// <param name="registerId">The register.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when a session is OPEN or CLOSING on the register.</returns>
    Task<bool> HasActiveSessionAsync(Guid registerId, CancellationToken cancellationToken = default);
}
