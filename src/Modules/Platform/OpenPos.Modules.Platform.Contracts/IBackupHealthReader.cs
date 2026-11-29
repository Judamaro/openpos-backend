// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Contracts;

/// <summary>Public API of the Platform module for the dashboard: is the installation backed up?</summary>
public interface IBackupHealthReader
{
    /// <summary>Reads the backup status. Joins the caller's transaction.</summary>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The status.</returns>
    Task<BackupHealth> GetAsync(CancellationToken cancellationToken = default);
}
