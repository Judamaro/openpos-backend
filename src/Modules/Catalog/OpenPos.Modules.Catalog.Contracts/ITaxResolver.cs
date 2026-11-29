// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>Public API: effective tax of a variant (spec CFG-05 RN-3 and RN-4).</summary>
public interface ITaxResolver
{
    /// <summary>
    /// Resolves product, then category, then ancestor categories, then the business default profile, and keeps the rates valid on the
    /// business-local date of <paramref name="instantUtc"/> (time zone of the business settings).
    /// </summary>
    /// <param name="variantId">The variant.</param>
    /// <param name="instantUtc">The instant at which the rates must be valid.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profile, or null when the variant does not exist or no profile applies (no default profile configured).</returns>
    Task<ResolvedTaxProfile?> ResolveAsync(Guid variantId, DateTimeOffset instantUtc, CancellationToken cancellationToken = default);
}
