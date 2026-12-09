// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Sync.Contracts;

/// <summary>Public API of Sync: the offline settings of the installation. Joins the caller's transaction.</summary>
public interface ISyncSettingsReader
{
    /// <summary>How many consecutive ticket numbers a terminal reserves in one block (default 200, between 10 and 10,000).</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The block size.</returns>
    Task<int> GetTicketBlockSizeAsync(CancellationToken cancellationToken = default);
}
