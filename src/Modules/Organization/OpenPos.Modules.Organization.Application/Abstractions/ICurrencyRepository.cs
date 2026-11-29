// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Persistence port of the ISO 4217 currency reference data.</summary>
public interface ICurrencyRepository
{
    /// <summary>Whether the currency code exists.</summary>
    /// <param name="code">ISO 4217 code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the currency exists.</returns>
    Task<bool> ExistsAsync(string code, CancellationToken cancellationToken);
}
