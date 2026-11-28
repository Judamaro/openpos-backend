// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Contracts;

/// <summary>Freezes the base currency once the first sale exists (CFG-01 RN-2).</summary>
public interface ICurrencyLock
{
    /// <summary>
    /// Sets <c>currency_locked_at</c> if it is still null. Sales calls this inside the transaction that completes a sale,
    /// so the lock and the first sale commit (or roll back) together. Idempotent.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the lock is recorded.</returns>
    Task LockOnFirstSaleAsync(CancellationToken cancellationToken = default);
}
