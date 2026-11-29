// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Maintenance;

/// <summary>Tells whether the installation is in maintenance mode (a restore is running, SEG-02 RN-5). Implemented by the Platform module.</summary>
public interface IMaintenanceModeProvider
{
    /// <summary>Reads the flag; implementations may cache it for a second or so.</summary>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>True while maintenance mode is on.</returns>
    Task<bool> IsActiveAsync(CancellationToken cancellationToken);
}
