// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>A line of a purchase as the counters need it.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="Sku">The SKU.</param>
/// <param name="Name">The name.</param>
/// <param name="Quantity">The quantity.</param>
internal sealed record StatLine(Guid VariantId, string Sku, string Name, decimal Quantity);
