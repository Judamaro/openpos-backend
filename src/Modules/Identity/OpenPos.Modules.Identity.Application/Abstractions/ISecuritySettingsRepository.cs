// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Persistence of the password and lockout policy.</summary>
public interface ISecuritySettingsRepository
{
    /// <summary>The single settings row, tracked (created with the defaults when missing).</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The settings.</returns>
    Task<SecuritySettings> GetAsync(CancellationToken cancellationToken);
}
