// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Abstractions;

/// <summary>Persistence port of the adjustment reason catalog.</summary>
public interface IAdjustmentReasonRepository
{
    /// <summary>The reason with the code, or null.</summary>
    /// <param name="code">Code of the reason.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reason, or null when it does not exist.</returns>
    Task<AdjustmentReason?> GetAsync(string code, CancellationToken cancellationToken);
}
