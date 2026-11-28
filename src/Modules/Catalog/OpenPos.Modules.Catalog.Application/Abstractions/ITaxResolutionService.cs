// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Resolves the effective tax profile (CFG-05 RN-3/RN-4) for a product or variant; shared by the API and <c>ITaxResolver</c>.</summary>
public interface ITaxResolutionService
{
    /// <summary>Resolves the tax profile of a product.</summary>
    /// <param name="productId">The product id.</param>
    /// <param name="instantUtc">The instant at which the rates must be valid.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result; null when the product does not exist. Its profile is null when nothing applies.</returns>
    Task<EffectiveTaxResult?> ResolveForProductAsync(Guid productId, DateTimeOffset instantUtc, CancellationToken cancellationToken);
}
