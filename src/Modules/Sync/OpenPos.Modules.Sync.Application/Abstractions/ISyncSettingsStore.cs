// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Abstractions;

/// <summary>Persistence port of the single-row offline settings.</summary>
public interface ISyncSettingsStore
{
    /// <summary>Reads the settings without tracking them.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The stored settings, or the defaults (with <c>Stored</c> false) while nothing was saved.</returns>
    Task<(SyncSettings Settings, bool Stored)> GetAsync(CancellationToken cancellationToken);

    /// <summary>Creates the row when it is missing and returns it tracked.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The tracked settings.</returns>
    Task<SyncSettings> GetForUpdateAsync(CancellationToken cancellationToken);

    /// <summary>Sets the version the client claims to have seen, so a concurrent change fails the save with VERSION_MISMATCH.</summary>
    /// <param name="settings">The tracked settings.</param>
    /// <param name="expectedVersion">The version from <c>If-Match</c>.</param>
    void SetExpectedVersion(SyncSettings settings, int expectedVersion);

    /// <summary>Advances the high-water mark of the repair of <c>sales.sales.sync_applied</c> (creates the row when it is missing, never moves it backwards); does not change the version.</summary>
    /// <param name="scannedUntil">The latest <c>received_at</c> seen.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task AdvanceSalesSyncAppliedScannedUntilAsync(DateTimeOffset scannedUntil, CancellationToken cancellationToken);

    /// <summary>Saves the changes.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveAsync(CancellationToken cancellationToken);
}
