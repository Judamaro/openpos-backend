// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Per-prefix counters used to generate SKUs.</summary>
public interface ISkuSequence
{
    /// <summary>Atomically reserves the next number of the prefix (the row lock is held until the transaction ends).</summary>
    /// <param name="prefix">The SKU prefix.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reserved number.</returns>
    Task<long> NextAsync(string prefix, CancellationToken cancellationToken);
}
