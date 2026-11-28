// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.SetupGate;

/// <summary>Tells whether the first-run setup wizard has been completed (CFG-01 RN-5). Implemented by the Organization module from F1.</summary>
public interface ISetupStatusProvider
{
    /// <summary>Checks whether the initial setup has been completed.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="true"/> when setup is completed.</returns>
    Task<bool> IsSetupCompletedAsync(CancellationToken cancellationToken);
}
