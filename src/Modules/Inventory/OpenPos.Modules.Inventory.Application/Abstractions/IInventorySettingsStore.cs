// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>Persistence port of the single-row inventory settings.</summary>
public interface IInventorySettingsStore
{
    /// <summary>The stored settings or the defaults when the row does not exist.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The settings.</returns>
    Task<InventorySettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>Inserts or updates the settings row.</summary>
    /// <param name="settings">The settings to store.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the row is written.</returns>
    Task SaveAsync(InventorySettings settings, CancellationToken cancellationToken);
}
