// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Services;

/// <summary>Implementation of <see cref="ICurrencyLock"/>.</summary>
/// <param name="session">The shared database session.</param>
/// <param name="clock">Source of the current instant.</param>
internal sealed class CurrencyLock(IDbSession session, IClock clock) : ICurrencyLock
{
    /// <inheritdoc />
    public Task LockOnFirstSaleAsync(CancellationToken cancellationToken = default) =>
        session.ExecuteAsync(
            "UPDATE organization.business_settings SET currency_locked_at = @now WHERE currency_locked_at IS NULL",
            new { now = clock.UtcNow.UtcDateTime },
            cancellationToken);
}
