// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Voids;

/// <summary>Reads the void reason catalog.</summary>
public interface IVoidReasonRepository
{
    /// <summary>The reason with that code, or null.</summary>
    /// <param name="code">The code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reason.</returns>
    Task<VoidReasonInfo?> FindAsync(string code, CancellationToken cancellationToken);

    /// <summary>The reasons, optionally only the active ones.</summary>
    /// <param name="activeOnly">Whether to list only active reasons.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reasons.</returns>
    Task<IReadOnlyList<VoidReasonInfo>> ListAsync(bool activeOnly, CancellationToken cancellationToken);
}
