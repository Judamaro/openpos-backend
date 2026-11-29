// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>Persistence port of the single-row inventory settings.</summary>
public interface IInventorySettingsStore
{
    /// <summary>The stored settings or the defaults when the row does not exist.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The settings.</returns>
    Task<InventorySettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>Inserts the settings row (expected version 0) or updates it when its version still is the expected one.</summary>
    /// <param name="settings">The settings to store.</param>
    /// <param name="expectedVersion">The version that was read (0 when no row existed).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>False when another writer changed the row meanwhile.</returns>
    Task<bool> SaveAsync(InventorySettings settings, int expectedVersion, CancellationToken cancellationToken);
}
