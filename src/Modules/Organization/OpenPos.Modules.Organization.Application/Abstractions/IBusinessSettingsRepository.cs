// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Persistence port of the business settings aggregate.</summary>
public interface IBusinessSettingsRepository
{
    /// <summary>The single settings row, tracked; null before setup.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The settings, or null.</returns>
    Task<BusinessSettings?> GetAsync(CancellationToken cancellationToken);

    /// <summary>Tracks the new settings row.</summary>
    /// <param name="settings">The settings to insert.</param>
    void Add(BusinessSettings settings);
}
