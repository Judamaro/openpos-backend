// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>Recomputed <c>customer_product_stats</c> row.</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="VariantId">The variant.</param>
/// <param name="Sku">The SKU.</param>
/// <param name="Name">The name.</param>
/// <param name="Units">The units.</param>
internal sealed record ExpectedProduct(Guid CustomerId, Guid VariantId, string Sku, string Name, decimal Units);
